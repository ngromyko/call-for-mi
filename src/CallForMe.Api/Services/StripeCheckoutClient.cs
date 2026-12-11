using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

/// <summary>What Stripe says about one Checkout page: where it is, whether it was paid, and for how much.</summary>
public sealed record StripeCheckoutSession(
    string Id,
    string? Url,
    string PaymentStatus,
    long AmountTotal,
    string Currency)
{
    public bool IsPaid => string.Equals(PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Everything needed to open a Checkout page for one top-up.</summary>
public sealed record StripeCheckoutOrder(
    string Reference,
    string ClientId,
    decimal Credits,
    long AmountMinor,
    string Currency,
    string SuccessUrl,
    string CancelUrl);

public sealed class StripeApiException : Exception
{
    public StripeApiException(string message, int statusCode)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }
}

/// <summary>
/// Talks to Stripe's HTTP API: one request opens a Checkout page, another reads it back.
/// Card and BLIK details are typed on Stripe's page and never reach this server.
/// </summary>
public sealed class StripeCheckoutClient
{
    private const string ApiBase = "https://api.stripe.com/v1";
    private const string ProductName = "Call For Me balance top-up";

    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<StripePaymentsOptions> _options;

    public StripeCheckoutClient(HttpClient httpClient, IOptionsMonitor<StripePaymentsOptions> options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public async Task<StripeCheckoutSession> CreateSessionAsync(StripeCheckoutOrder order, CancellationToken cancellationToken)
    {
        var credits = order.Credits.ToString("0.##", CultureInfo.InvariantCulture);
        var fields = new List<KeyValuePair<string, string>>
        {
            new("mode", "payment"),
            new("success_url", order.SuccessUrl),
            new("cancel_url", order.CancelUrl),
            new("client_reference_id", order.Reference),
            new("line_items[0][quantity]", "1"),
            new("line_items[0][price_data][currency]", order.Currency),
            new("line_items[0][price_data][unit_amount]", order.AmountMinor.ToString(CultureInfo.InvariantCulture)),
            new("line_items[0][price_data][product_data][name]", ProductName),
            new("line_items[0][price_data][product_data][description]", $"{credits} USD on your balance for calls"),
            new("metadata[purpose]", "balance_topup"),
            new("metadata[reference]", order.Reference),
            new("metadata[client_id]", order.ClientId),
            new("metadata[credits]", credits),
            new("payment_intent_data[description]", $"{ProductName} {order.Reference}"),
            new("payment_intent_data[metadata][reference]", order.Reference),
            new("payment_intent_data[metadata][client_id]", order.ClientId)
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ApiBase}/checkout/sessions");
        request.Content = new FormUrlEncodedContent(fields);
        // A repeated request with the same reference returns the same page instead of opening a second charge.
        request.Headers.TryAddWithoutValidation("Idempotency-Key", order.Reference);
        return await SendAsync(request, cancellationToken);
    }

    public async Task<StripeCheckoutSession> GetSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{ApiBase}/checkout/sessions/{Uri.EscapeDataString(sessionId)}");
        return await SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// Stripe's fee for a paid Checkout page, as a share of the payment (fee / amount in the settlement currency),
    /// so it can be applied to the credits without any exchange rate. Null while Stripe has not settled it yet.
    /// </summary>
    public async Task<decimal?> GetFeeShareAsync(string sessionId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{ApiBase}/checkout/sessions/{Uri.EscapeDataString(sessionId)}?expand[]=payment_intent.latest_charge.balance_transaction");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.CurrentValue.SecretKey.Trim());
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new StripeApiException(ReadError(body) ?? $"Stripe returned HTTP {(int)response.StatusCode}.", (int)response.StatusCode);
        }

        return ReadFeeShare(body);
    }

    public static decimal? ReadFeeShare(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("payment_intent", out var intent) || intent.ValueKind != JsonValueKind.Object ||
                !intent.TryGetProperty("latest_charge", out var charge) || charge.ValueKind != JsonValueKind.Object ||
                !charge.TryGetProperty("balance_transaction", out var transaction) || transaction.ValueKind != JsonValueKind.Object ||
                !transaction.TryGetProperty("amount", out var amount) || !amount.TryGetInt64(out var total) || total <= 0 ||
                !transaction.TryGetProperty("fee", out var fee) || !fee.TryGetInt64(out var feeMinor))
            {
                return null;
            }

            return (decimal)feeMinor / total;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<StripeCheckoutSession> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.CurrentValue.SecretKey.Trim());
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new StripeApiException(
                ReadError(body) ?? $"Stripe returned HTTP {(int)response.StatusCode}.",
                (int)response.StatusCode);
        }

        return ParseSession(body)
            ?? throw new StripeApiException("Stripe returned an unexpected response.", (int)response.StatusCode);
    }

    public static StripeCheckoutSession? ParseSession(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return ReadSession(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static StripeCheckoutSession? ReadSession(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var id = ReadString(element, "id");
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        long amountTotal = 0;
        if (element.TryGetProperty("amount_total", out var amount) &&
            amount.ValueKind == JsonValueKind.Number &&
            amount.TryGetInt64(out var parsedAmount))
        {
            amountTotal = parsedAmount;
        }

        return new StripeCheckoutSession(
            id,
            ReadString(element, "url"),
            ReadString(element, "payment_status") ?? "",
            amountTotal,
            (ReadString(element, "currency") ?? "").ToLowerInvariant());
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? ReadError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.Object
                    ? ReadString(error, "message")
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Checks that a webhook really came from Stripe: the "Stripe-Signature" header carries a timestamp and
/// an HMAC-SHA256 of "timestamp.body" made with the endpoint's signing secret.
/// </summary>
public static class StripeSignature
{
    public static readonly TimeSpan DefaultTolerance = TimeSpan.FromMinutes(5);

    public static bool IsValid(string payload, string? header, string secret, DateTimeOffset now, TimeSpan? tolerance = null)
    {
        if (string.IsNullOrWhiteSpace(header) || string.IsNullOrWhiteSpace(secret))
        {
            return false;
        }

        long? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = part[..separator];
            var value = part[(separator + 1)..];
            if (key == "t")
            {
                if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                {
                    timestamp = parsed;
                }
            }
            else if (key == "v1")
            {
                signatures.Add(value);
            }
        }

        // Year 3000 in Unix seconds: anything beyond is not a real timestamp.
        if (timestamp is null || timestamp.Value > 32_503_680_000 || signatures.Count == 0)
        {
            return false;
        }

        var age = now - DateTimeOffset.FromUnixTimeSeconds(timestamp.Value);
        if (age.Duration() > (tolerance ?? DefaultTolerance))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Compute(payload, timestamp.Value, secret));
        foreach (var signature in signatures)
        {
            var candidate = Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant());
            if (CryptographicOperations.FixedTimeEquals(candidate, expected))
            {
                return true;
            }
        }

        return false;
    }

    public static string Compute(string payload, long timestamp, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var signed = $"{timestamp.ToString(CultureInfo.InvariantCulture)}.{payload}";
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(signed))).ToLowerInvariant();
    }
}
