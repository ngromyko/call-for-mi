using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

/// <summary>
/// Card and BLIK top-ups through Stripe Checkout. The balance grows only after Stripe itself says the page was paid:
/// either through the signed webhook or when the app asks Stripe about the page on the way back.
/// Returning to the site with "?payment=success" proves nothing by itself.
/// </summary>
public static class StripeEndpoints
{
    public static void MapStripeEndpoints(this WebApplication app)
    {
        app.MapPost("/api/stripe/checkout", async (
            HttpContext context,
            CreateStripeCheckoutRequest request,
            IOptionsMonitor<StripePaymentsOptions> stripe,
            IOptionsMonitor<TwilioOptions> twilio,
            StripeCheckoutClient client,
            IStripePaymentStore payments,
            FxRates fx,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return UserRequired();
            }

            var options = stripe.CurrentValue;
            if (!options.IsConfigured)
            {
                return Results.Problem(
                    title: "Card payments are not configured",
                    detail: "Оплата картой пока не настроена.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var credits = decimal.Round(request.Credits, 2, MidpointRounding.AwayFromZero);
            if (credits < options.MinCredits || credits > options.MaxCredits)
            {
                var min = options.MinCredits.ToString("0.##", CultureInfo.InvariantCulture);
                var max = options.MaxCredits.ToString("0.##", CultureInfo.InvariantCulture);
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["credits"] = [$"За один платёж можно пополнить баланс на сумму от {min} до {max} USD."]
                });
            }

            var reference = NewReference();
            var origin = PublicOrigin(context.Request, twilio.CurrentValue);
            // The customer pays in the currency their app shows; the rate is the same one the app shows prices at.
            var charge = options.ChargeFor(request.Currency, (await fx.GetAsync(cancellationToken)).Rates);
            var order = new StripeCheckoutOrder(
                reference,
                BalanceClientId(userId.Value),
                credits,
                StripePaymentsOptions.AmountMinor(credits, charge.PricePerCredit),
                charge.Currency,
                $"{origin}/?payment=success&ref={Uri.EscapeDataString(reference)}",
                $"{origin}/?payment=cancelled");
            var logger = loggerFactory.CreateLogger("CallForMe.Stripe");

            try
            {
                var session = await client.CreateSessionAsync(order, cancellationToken);
                if (string.IsNullOrWhiteSpace(session.Url))
                {
                    logger.LogWarning("Stripe opened checkout {SessionId} without a page address.", session.Id);
                    return CheckoutFailed();
                }

                // The top-up is written down before the customer gets the link, so a payment can never arrive for a page we do not know.
                await payments.CreateAsync(
                    order.ClientId,
                    order.Reference,
                    session.Id,
                    order.Currency,
                    order.AmountMinor,
                    order.Credits,
                    cancellationToken);
                return Results.Ok(new { url = session.Url, reference = order.Reference });
            }
            catch (Exception exception) when (exception is StripeApiException or HttpRequestException)
            {
                logger.LogWarning(exception, "Stripe checkout could not be opened.");
                return CheckoutFailed();
            }
        });

        app.MapPost("/api/stripe/checkout/{reference}/check", async (
            string reference,
            HttpContext context,
            IOptionsMonitor<StripePaymentsOptions> stripe,
            StripeCheckoutClient client,
            IStripePaymentStore payments,
            IBillingRepository billing,
            ReferralService referrals,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return UserRequired();
            }

            var clientId = BalanceClientId(userId.Value);
            var payment = await payments.FindByReferenceAsync(reference, cancellationToken);
            if (payment is null || payment.ClientId != clientId)
            {
                return Results.NotFound();
            }

            if (payment.Status != SqliteStripePaymentStore.Confirmed && stripe.CurrentValue.IsConfigured)
            {
                var logger = loggerFactory.CreateLogger("CallForMe.Stripe");
                try
                {
                    var session = await client.GetSessionAsync(payment.SessionId, cancellationToken);
                    if (session.IsPaid)
                    {
                        var result = await payments.ConfirmAsync(session.Id, session.Currency, session.AmountTotal, cancellationToken);
                        LogMismatch(logger, result, session);
                        if (result.Outcome == StripeConfirmOutcome.Credited && result.Payment is not null)
                        {
                            await referrals.RewardAfterPaymentAsync(result.Payment.ClientId, cancellationToken);
                            ReportPurchase(context.RequestServices, result.Payment);
                        }
                        payment = await payments.FindByReferenceAsync(reference, cancellationToken) ?? payment;
                    }
                }
                catch (Exception exception) when (exception is StripeApiException or HttpRequestException)
                {
                    logger.LogWarning(exception, "Stripe payment {Reference} could not be checked.", reference);
                }
            }

            return Results.Ok(new
            {
                status = payment.Status,
                credits = payment.CreditsAmount,
                // What the card paid, for the ads' purchase conversion.
                amount = payment.AmountMinor / 100m,
                currency = payment.Currency,
                balance = await billing.GetBalanceAsync(clientId, cancellationToken)
            });
        });

        app.MapPost("/api/stripe/webhook", async (
            HttpRequest request,
            IOptionsMonitor<StripePaymentsOptions> stripe,
            IStripePaymentStore payments,
            ReferralService referrals,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var options = stripe.CurrentValue;
            if (!StripePaymentsOptions.IsLikelyWebhookSecret(options.WebhookSecret))
            {
                return Results.NotFound();
            }

            string payload;
            using (var reader = new StreamReader(request.Body, Encoding.UTF8))
            {
                payload = await reader.ReadToEndAsync(cancellationToken);
            }

            var signature = request.Headers["Stripe-Signature"].ToString();
            if (!StripeSignature.IsValid(payload, signature, options.WebhookSecret.Trim(), DateTimeOffset.UtcNow))
            {
                return Results.BadRequest(new { error = "Invalid Stripe signature." });
            }

            string eventType;
            StripeCheckoutSession? session;
            try
            {
                using var document = JsonDocument.Parse(payload);
                var root = document.RootElement;
                eventType = root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("type", out var type) &&
                    type.ValueKind == JsonValueKind.String
                        ? type.GetString() ?? ""
                        : "";
                session = root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("data", out var data) &&
                    data.ValueKind == JsonValueKind.Object &&
                    data.TryGetProperty("object", out var checkout)
                        ? StripeCheckoutClient.ReadSession(checkout)
                        : null;
            }
            catch (JsonException)
            {
                return Results.BadRequest(new { error = "Invalid payload." });
            }

            // Other events, unpaid pages and pages opened by other products on the same Stripe account are acknowledged and ignored.
            if (eventType is "checkout.session.completed" or "checkout.session.async_payment_succeeded" &&
                session is not null &&
                session.IsPaid)
            {
                var result = await payments.ConfirmAsync(session.Id, session.Currency, session.AmountTotal, cancellationToken);
                LogMismatch(loggerFactory.CreateLogger("CallForMe.Stripe"), result, session);
                if (result.Outcome == StripeConfirmOutcome.Credited && result.Payment is not null)
                {
                    await referrals.RewardAfterPaymentAsync(result.Payment.ClientId, cancellationToken);
                    ReportPurchase(request.HttpContext.RequestServices, result.Payment);
                }
            }

            return Results.Ok(new { received = true });
        });

        app.MapGet("/api/admin/stripe-payments", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IStripePaymentStore payments,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await payments.ListAsync(null, cancellationToken));
        });
    }

    private static IResult CheckoutFailed() => Results.Problem(
        title: "Stripe checkout failed",
        detail: "Не удалось открыть страницу оплаты. Попробуйте ещё раз.",
        statusCode: StatusCodes.Status502BadGateway);

    private static void LogMismatch(ILogger logger, StripeConfirmResult result, StripeCheckoutSession session)
    {
        if (result.Outcome == StripeConfirmOutcome.Mismatch)
        {
            logger.LogError(
                "Stripe page {SessionId} was paid as {Amount} {Currency}, which is not what the top-up was opened for. No credits were added.",
                session.Id,
                session.AmountTotal,
                session.Currency);
        }
    }

    private static string NewReference() =>
        $"CFM-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(5))}";

    /// <summary>
    /// Where Stripe sends the customer back. On a developer machine that is the local address; on the server it is the
    /// public site address, because behind the proxy the request itself may look like plain http.
    /// </summary>
    private static string PublicOrigin(HttpRequest request, TwilioOptions twilio)
    {
        var host = request.Host;
        if (host.Host is "localhost" or "127.0.0.1" or "[::1]")
        {
            return $"{request.Scheme}://{host.Value}";
        }

        return TwilioOptions.IsUsablePublicBaseUrl(twilio.PublicBaseUrl)
            ? twilio.PublicBaseUrl.Trim().TrimEnd('/')
            : $"https://{host.Value}";
    }

    // The pixel reports the same purchase as "stripe-" and the reference, so Meta counts it once.
    private static void ReportPurchase(IServiceProvider services, StripePaymentView payment) =>
        services.GetService<MetaConversions>()?.TrackPurchase(
            payment.ClientId, $"stripe-{payment.Reference}", payment.AmountMinor / 100m, payment.Currency);
}
