using System.Text.Json;

namespace CallForMe.Api.Services;

/// <summary>
/// Exchange rates from USD (credits are dollars) to the currencies prices can be shown in.
/// Fetched from a free public source at most every 12 hours; on failure the last known or built-in rates are used.
/// Nothing about the user is sent: the request is the same for everyone.
/// </summary>
public sealed class FxRates(IHttpClientFactory httpClientFactory, ILogger<FxRates> logger)
{
    public static readonly string[] DisplayCurrencies = ["USD", "EUR", "PLN", "UAH", "GBP", "CZK", "CAD", "AUD", "CHF", "SEK", "NOK", "DKK"];

    // Rough fallbacks, used only until the first successful fetch.
    private static readonly IReadOnlyDictionary<string, decimal> Fallback = new Dictionary<string, decimal>
    {
        ["USD"] = 1m, ["EUR"] = 0.86m, ["PLN"] = 3.65m, ["UAH"] = 41.5m, ["GBP"] = 0.75m, ["CZK"] = 21m,
        ["CAD"] = 1.37m, ["AUD"] = 1.52m, ["CHF"] = 0.80m, ["SEK"] = 9.5m, ["NOK"] = 10.1m, ["DKK"] = 6.4m
    };

    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(12);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyDictionary<string, decimal> _rates = Fallback;
    private DateTimeOffset _fetchedAt = DateTimeOffset.MinValue;

    public async Task<(IReadOnlyDictionary<string, decimal> Rates, DateTimeOffset? AsOf)> GetAsync(CancellationToken ct)
    {
        if (DateTimeOffset.UtcNow - _fetchedAt < MaxAge) return (_rates, _fetchedAt);
        if (!await _gate.WaitAsync(0, ct)) return (_rates, _fetchedAt == DateTimeOffset.MinValue ? null : _fetchedAt);
        try
        {
            var client = httpClientFactory.CreateClient(nameof(FxRates));
            client.Timeout = TimeSpan.FromSeconds(6);
            using var response = await client.GetAsync("https://open.er-api.com/v6/latest/USD", ct);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
            var all = doc.RootElement.GetProperty("rates");
            var rates = new Dictionary<string, decimal>();
            foreach (var code in DisplayCurrencies)
            {
                rates[code] = all.TryGetProperty(code, out var value) && value.TryGetDecimal(out var rate) && rate > 0
                    ? rate
                    : Fallback[code];
            }
            _rates = rates;
            _fetchedAt = DateTimeOffset.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Exchange rates could not be fetched; keeping the last known rates");
            // Try again in an hour rather than on every request.
            _fetchedAt = DateTimeOffset.UtcNow - MaxAge + TimeSpan.FromHours(1);
        }
        finally
        {
            _gate.Release();
        }
        return (_rates, _fetchedAt);
    }
}
