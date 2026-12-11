using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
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
        // Bot-to-bot call rehearsals: our Gemini agent against a Gemini playing the other side, no phone call.
        app.MapGet("/api/admin/rehearsals", (HttpRequest request, IOptionsMonitor<AdminOptions> admin) =>
            !IsAdmin(request, admin.CurrentValue)
                ? AdminRequired()
                : Results.Ok(new
                {
                    scenarios = CallRehearsals.Scenarios.Select(item => new { item.Id, item.Title, item.Goal, item.Language, item.MaxSeconds }),
                    reports = CallRehearsals.Recent()
                }));

        app.MapPost("/api/admin/rehearsals", (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            IOptionsMonitor<CallAgentOptions> agent,
            IGeminiLiveConnector connector,
            ILoggerFactory loggers) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var wanted = Query(request, "scenario", "all");
            var scenarios = CallRehearsals.Scenarios.Where(item => wanted == "all" || item.Id == wanted).ToList();
            if (scenarios.Count == 0)
            {
                return Results.BadRequest(new { error = "Unknown scenario." });
            }

            var model = Query(request, "model", "");
            var voice = Query(request, "voice", "");
            var logger = loggers.CreateLogger("CallRehearsal");
            var started = scenarios
                .Select(item => CallRehearsals.Start(item, connector, gemini.CurrentValue, agent.CurrentValue, logger, model, voice))
                .ToList();
            return Results.Ok(new { reports = started });
        });

        app.MapGet("/api/admin/rehearsals/{id}", (string id, HttpRequest request, IOptionsMonitor<AdminOptions> admin) =>
            !IsAdmin(request, admin.CurrentValue)
                ? AdminRequired()
                : CallRehearsals.Find(id) is { } report ? Results.Ok(report) : Results.NotFound());

        app.MapGet("/api/admin/rehearsals/{id}/audio", (string id, HttpRequest request, IOptionsMonitor<AdminOptions> admin) =>
            !IsAdmin(request, admin.CurrentValue)
                ? AdminRequired()
                : CallRehearsals.Find(id)?.Recording is { Length: > 44 } wav ? Results.File(wav, "audio/wav") : Results.NotFound());

        // When things happened on a real call (sound, words, speech, cut-offs, notes), without what was said.
        app.MapGet("/api/admin/calls/{id:guid}/trace", async (Guid id, HttpRequest request, IOptionsMonitor<AdminOptions> admin, CallTraceStore traces, CancellationToken cancellationToken) =>
            !IsAdmin(request, admin.CurrentValue)
                ? AdminRequired()
                : await traces.FindAsync(id, cancellationToken) is { } trace ? Results.Text(trace) : Results.NotFound());

        app.MapPost("/api/admin/gemini-selftest", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            IGeminiLiveConnector connector,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var options = gemini.CurrentValue;
            var language = Query(request, "lang", "ru-RU");
            var voice = Query(request, "voice", string.IsNullOrWhiteSpace(options.Voice) ? GeminiLiveOptions.DefaultVoice : options.Voice.Trim());
            var probe = await GeminiProbe.RunAsync(connector, options, voice, language, "Поздоровайся и скажи, что связь работает.", cancellationToken);
            return Results.Ok(new
            {
                ok = probe.Error is null && probe.Audio.Length > 0,
                stage = probe.Stage,
                error = probe.Error,
                model = options.ModelOrDefault,
                voice,
                language,
                setupMs = probe.SetupMs,
                firstAudioMs = probe.FirstAudioMs,
                replyMs = probe.ReplyMs,
                audioSeconds = Math.Round(probe.Audio.Length / 2.0 / GeminiLiveProtocol.OutputSampleRate, 2),
                transcript = probe.Transcript
            });
        });

    }

    private static string Query(HttpRequest request, string name, string fallback) =>
        request.Query[name].ToString().Trim() is { Length: > 0 and <= 40 } value ? value : fallback;
}

/// <summary>One short Gemini Live turn outside a call: for the admin's self-test and voice samples.</summary>
internal static class GeminiProbe
{
    internal sealed record Result(string Stage, string? Error, long? SetupMs, long? FirstAudioMs, long? ReplyMs, byte[] Audio, string Transcript);

    public static async Task<Result> RunAsync(
        IGeminiLiveConnector connector,
        GeminiLiveOptions options,
        string voice,
        string language,
        string ask,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            return new Result("key", "Gemini API key is not set.", null, null, null, [], "");
        }

        var setup = new GeminiSessionSetup(
            options.ModelOrDefault,
            "You are a phone assistant. Answer with one or two natural sentences in the requested language, as you would speak on a phone call.",
            voice,
            language,
            [],
            ThinkingLevel: string.IsNullOrWhiteSpace(options.ThinkingLevel) ? null : options.ThinkingLevel);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        long? setupMs = null, firstAudioMs = null, doneMs = null;
        using var audio = new MemoryStream();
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
                    await session.SendAsync(GeminiLiveProtocol.Text(ask), timeout.Token);
                }

                foreach (var chunk in message.Audio)
                {
                    firstAudioMs ??= clock.ElapsedMilliseconds;
                    audio.Write(chunk);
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
        catch (GeminiLiveException exception)
        {
            error = exception.Message;
        }

        return new Result(
            stage,
            error,
            setupMs,
            firstAudioMs is null || setupMs is null ? null : firstAudioMs - setupMs,
            doneMs is null || setupMs is null ? null : doneMs - setupMs,
            audio.ToArray(),
            transcript.ToString().Trim());
    }
}
