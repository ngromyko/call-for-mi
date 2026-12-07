using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;
using static CallForMe.Api.Endpoints.PaymentHelpers;

namespace CallForMe.Api.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        app.MapGet("/api/admin/status", (HttpRequest request, IOptionsMonitor<AdminOptions> admin) => Results.Ok(new
        {
            configured = admin.CurrentValue.IsConfigured,
            authenticated = IsAdmin(request, admin.CurrentValue)
        }));

        app.MapGet("/api/admin/users", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IUserRepository users,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await users.ListWithStatsAsync(cancellationToken));
        });

        app.MapGet("/api/admin/promocodes", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await billing.ListPromoCodesAsync(cancellationToken));
        });

        app.MapPost("/api/admin/promocodes", async (
            CreatePromoCodeRequest request,
            HttpRequest httpRequest,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var errors = ValidateCreatePromoCode(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var promo = await billing.CreatePromoCodeAsync(
                request.Code.Trim(),
                request.Amount,
                request.MaxRedemptions,
                request.ExpiresAt,
                cancellationToken);
            return Results.Created($"/api/admin/promocodes/{promo.Id}", promo);
        });

        app.MapPatch("/api/admin/promocodes/{id:guid}", async (
            Guid id,
            SetPromoCodeActiveRequest request,
            HttpRequest httpRequest,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var promo = await billing.SetPromoCodeActiveAsync(id, request.Active, cancellationToken);
            return promo is null ? Results.NotFound() : Results.Ok(promo);
        });

        app.MapGet("/api/admin/ton-payments", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await billing.ListTonPaymentsAsync(null, cancellationToken));
        });

        // Opens one Gemini Live session with the saved key and model, asks for a short spoken reply and reports what
        // came back and how fast, so the engine can be checked without placing a phone call. The key is never returned.
        app.MapPost("/api/admin/gemini-selftest", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            Services.GeminiLive.IGeminiLiveConnector connector,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var options = gemini.CurrentValue;
            if (!options.IsConfigured)
            {
                return Results.Ok(new { ok = false, stage = "key", error = "Gemini API key is not set." });
            }

            var language = (request.Query["lang"].ToString() is { Length: > 0 } lang ? lang : "ru-RU").Trim();
            var voice = string.IsNullOrWhiteSpace(options.Voice) ? GeminiLiveOptions.DefaultVoice : options.Voice.Trim();
            var setup = new Services.GeminiLive.GeminiSessionSetup(
                options.ModelOrDefault,
                "You are a phone assistant being health-checked. Answer in one short sentence in the requested language.",
                voice,
                language,
                [],
                ThinkingLevel: string.IsNullOrWhiteSpace(options.ThinkingLevel) ? null : options.ThinkingLevel);

            var clock = System.Diagnostics.Stopwatch.StartNew();
            long? setupMs = null, firstAudioMs = null, doneMs = null;
            var audioBytes = 0;
            var transcript = new System.Text.StringBuilder();
            string? error = null;
            var stage = "connect";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            try
            {
                await using var session = await connector.ConnectAsync(setup, timeout.Token);
                stage = "setup";
                while (true)
                {
                    var message = await session.ReceiveAsync(timeout.Token);
                    if (message is null)
                    {
                        error ??= "Gemini closed the session.";
                        break;
                    }

                    if (message.Error is not null)
                    {
                        error = message.Error;
                        break;
                    }

                    if (message.SetupComplete && setupMs is null)
                    {
                        setupMs = clock.ElapsedMilliseconds;
                        stage = "reply";
                        await session.SendAsync(
                            Services.GeminiLive.GeminiLiveProtocol.Text("Поздоровайся и скажи, что связь работает."),
                            timeout.Token);
                    }

                    foreach (var chunk in message.Audio)
                    {
                        firstAudioMs ??= clock.ElapsedMilliseconds;
                        audioBytes += chunk.Length;
                    }

                    if (!string.IsNullOrEmpty(message.OutputTranscription))
                    {
                        transcript.Append(message.OutputTranscription);
                    }

                    if (message.TurnComplete && setupMs is not null)
                    {
                        doneMs = clock.ElapsedMilliseconds;
                        stage = "done";
                        break;
                    }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                error = $"Timed out at stage '{stage}' after {clock.ElapsedMilliseconds} ms.";
            }
            catch (Services.GeminiLive.GeminiLiveException exception)
            {
                error = exception.Message;
            }

            return Results.Ok(new
            {
                ok = error is null && audioBytes > 0,
                stage,
                error,
                model = options.ModelOrDefault,
                voice,
                language,
                setupMs,
                firstAudioMs = firstAudioMs is null || setupMs is null ? null : firstAudioMs - setupMs,
                replyMs = doneMs is null || setupMs is null ? null : doneMs - setupMs,
                audioSeconds = Math.Round(audioBytes / 2.0 / Services.GeminiLive.GeminiLiveProtocol.OutputSampleRate, 2),
                transcript = transcript.ToString().Trim()
            });
        });
    }
}
