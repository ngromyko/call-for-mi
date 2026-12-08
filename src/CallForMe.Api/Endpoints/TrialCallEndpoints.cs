using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.CallHelpers;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

/// <summary>Free trial runs of a call: typed, or a call into the browser. See <see cref="TrialCalls"/>.</summary>
public static class TrialCallEndpoints
{
    public static void MapTrialCallEndpoints(this WebApplication app)
    {
        // A token for the browser to receive the trial call (Twilio Voice SDK). Asked for before the call starts,
        // so the browser is already listening when Twilio rings it.
        app.MapPost("/api/calls/trial/voice-token", async (
            HttpContext context,
            TwilioCallService twilio,
            TwilioBrowserCalls browserCalls,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return UserRequired();
            }

            if (!twilio.IsConfigured)
            {
                return Results.Problem(title: "Twilio is not configured", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            try
            {
                var token = await browserCalls.CreateTokenAsync(userId.Value, cancellationToken);
                return Results.Ok(new { token, identity = TwilioBrowserCalls.IdentityFor(userId.Value) });
            }
            catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException)
            {
                loggerFactory.CreateLogger("TrialCalls").LogWarning(exception, "Could not create a browser call token.");
                return Results.Problem(
                    title: "Voice trial unavailable",
                    detail: "Не удалось подготовить звонок в браузер. Попробуйте позже.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });

        // What the next voice trial costs this user: the first one is free.
        app.MapGet("/api/calls/trial/terms", async (
            HttpContext context,
            ICallRepository repository,
            IOptionsMonitor<AdminOptions> admin,
            CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            var isAdmin = IsAdmin(context.Request, admin.CurrentValue);
            var free = isAdmin || userId is null ||
                TrialCalls.HasFreeVoice(await repository.ListForUserAsync(userId.Value, cancellationToken));
            return Results.Ok(new { freeVoice = free, voicePrice = TrialCalls.VoicePrice, text = isAdmin });
        });

        app.MapPost("/api/calls/trial", async (
            CreateTrialCallRequest request,
            HttpContext context,
            ICallRepository repository,
            TwilioCallService twilio,
            TrialCalls trials,
            CallAgentManager agents,
            IOptionsMonitor<AiOptions> ai,
            IOptionsMonitor<AdminOptions> admin,
            IOptionsMonitor<CallEngineOptions> engine,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return UserRequired();
            }

            var mode = TrialCalls.NormalizeMode(request.Mode);
            var isAdmin = IsAdmin(context.Request, admin.CurrentValue);
            if (mode == TrialCalls.Text && !isAdmin)
            {
                // Typing the other side's lines told people little about the product: it is kept for testing only.
                return Results.Problem(title: "Text trial is for admins", statusCode: StatusCodes.Status403Forbidden);
            }

            var errors = new Dictionary<string, string[]>();
            if (mode is null)
            {
                errors["mode"] = ["Mode must be \"text\" or \"voice\"."];
            }

            if (string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Trim().Length < 10)
            {
                errors["prompt"] = ["Prompt must contain at least 10 characters."];
            }

            // The number is optional: it only helps guess the language and is never dialled.
            var calls = await repository.ListForUserAsync(userId.Value, cancellationToken);
            var phoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber)
                ? ""
                : PhoneNumbers.Normalize(request.PhoneNumber, CallLanguages.CountryCode(calls.FirstOrDefault()?.PhoneNumber)) ?? "";
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            if (!ai.CurrentValue.IsConfigured)
            {
                return Results.Problem(title: "AI is not configured", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            if (!isAdmin && TrialCalls.CountToday(calls, DateTimeOffset.UtcNow) >= TrialCalls.DailyLimit)
            {
                return Results.Problem(
                    title: "Trial limit reached",
                    detail: $"Сегодня уже {TrialCalls.DailyLimit} проверок. Завтра можно снова.",
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            if (mode == TrialCalls.Voice && !twilio.IsConfigured)
            {
                return Results.Problem(title: "Twilio is not configured", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var userLanguage = CleanUserLanguage(request.UserLanguage);
            var language = NormalizeCallLanguage(request.Language, phoneNumber);
            if (language == "auto" && mode == TrialCalls.Voice)
            {
                // Speech recognition needs one concrete language; with no number to guess from, the user's own.
                language = userLanguage;
            }

            var call = new CallSession
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                DisplayName = CreateDisplayName(request.DisplayName, request.Prompt),
                NamedByUser = !string.IsNullOrWhiteSpace(request.DisplayName),
                PhoneNumber = phoneNumber,
                Prompt = request.Prompt.Trim(),
                Context = CallContext.Clean(request.Context),
                Language = language,
                LanguageByUser = !string.IsNullOrWhiteSpace(request.Language) &&
                    !request.Language.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase),
                UserLanguage = userLanguage,
                AutoPilot = request.AutoPilot,
                RecordingConsentConfirmed = true,
                TestMode = mode,
                // Typed trials always use the text assistant; a voice trial may ask for an engine (Gemini only if it has a key).
                Engine = mode == TrialCalls.Text
                    ? CallEngineOptions.ConversationRelay
                    : ChooseEngine(request.Engine, engine.CurrentValue, gemini.CurrentValue),
                Status = mode == TrialCalls.Text ? CallStatus.InProgress : CallStatus.Queued,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            // The free voice trial is used up: this one is paid for up front, at about what it costs us.
            var paid = mode == TrialCalls.Voice && !isAdmin && !TrialCalls.HasFreeVoice(calls);
            var balanceClientId = BalanceClientId(userId.Value);
            if (paid)
            {
                var (balance, _) = await billing.DebitBalanceAsync(balanceClientId, TrialCalls.VoicePrice, cancellationToken);
                if (balance is null)
                {
                    return Results.Problem(
                        title: "Insufficient balance",
                        detail: "Бесплатная проверка уже использована, а на балансе не хватает на следующую.",
                        statusCode: StatusCodes.Status402PaymentRequired);
                }
            }

            await repository.CreateAsync(call, cancellationToken);

            if (mode == TrialCalls.Text)
            {
                await trials.StartTextAsync(call, cancellationToken);
                return Results.Ok(await repository.GetAsync(call.Id, cancellationToken));
            }

            try
            {
                var sid = await twilio.StartCallAsync(
                    call,
                    cancellationToken,
                    to: $"client:{TwilioBrowserCalls.IdentityFor(userId.Value)}",
                    timeLimitSeconds: isAdmin ? TrialCalls.AdminVoiceSeconds : TrialCalls.VoiceSeconds);
                call = (await repository.MutateAsync(call.Id, stored =>
                {
                    stored.TwilioCallSid = sid;
                    if (stored.Status is CallStatus.Queued or CallStatus.Created)
                    {
                        stored.Status = CallStatus.Calling;
                    }

                    stored.UpdatedAt = DateTimeOffset.UtcNow;
                }, cancellationToken))!;
                if (call.Engine == CallEngineOptions.ConversationRelay)
                {
                    agents.PrepareOpening(call);
                }
            }
            catch (TwilioApiException exception)
            {
                if (paid)
                {
                    await billing.CreditBalanceAsync(balanceClientId, TrialCalls.VoicePrice, CancellationToken.None);
                }

                await repository.MutateAsync(call.Id, stored =>
                {
                    stored.Status = CallStatus.Failed;
                    stored.Error = exception.Message;
                    stored.UpdatedAt = DateTimeOffset.UtcNow;
                }, cancellationToken);
                return Results.Problem(title: "Twilio call failed", detail: exception.Message, statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Ok(call);
        });

        // The sound of a voice trial, to listen back: only its owner gets it, with ranges so Safari can play it.
        // HEAD tells the page whether there is one and how long it is, since Safari on iPhone loads nothing ahead.
        app.MapMethods("/api/calls/{id:guid}/recording", ["GET", "HEAD"], async (
            Guid id,
            HttpContext context,
            ICallRepository repository,
            CancellationToken cancellationToken) =>
        {
            var call = await repository.GetAsync(id, cancellationToken);
            var path = TrialRecording.PathFor(id);
            if (call is null || !CanAccessCall(call, CurrentUserId(context)) || call.TestMode != TrialCalls.Voice || !File.Exists(path))
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "private, max-age=3600";
            context.Response.Headers["X-Audio-Seconds"] = WavSeconds(path);
            return Results.File(path, "audio/wav", enableRangeProcessing: true);
        });

        // The sample call every visitor sees, recorded for real in the site language (made once, about a minute).
        app.MapGet("/api/demo-call", async (string? locale, DemoCallRecording demo, CancellationToken cancellationToken) =>
            demo.Enabled && await demo.GetAsync(locale, cancellationToken) is { } data ? Results.Ok(data) : Results.NotFound());

        app.MapMethods("/api/demo-call/recording", ["GET", "HEAD"], (string? locale, HttpContext context) =>
        {
            var path = DemoCallRecording.AudioPath(DemoCallRecording.Locale(locale));
            if (!File.Exists(path))
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "public, max-age=86400";
            context.Response.Headers["X-Audio-Seconds"] = WavSeconds(path);
            return Results.File(path, "audio/wav", enableRangeProcessing: true);
        });

        // The other side's line in a typed trial.
        app.MapPost("/api/calls/{id:guid}/trial-line", async (
            Guid id,
            TrialLineRequest request,
            HttpContext context,
            ICallRepository repository,
            TrialCalls trials,
            ConversationOrchestrator orchestrator,
            CancellationToken cancellationToken) =>
        {
            var call = await repository.GetAsync(id, cancellationToken);
            if (call is null || !CanAccessCall(call, CurrentUserId(context)) || call.TestMode != TrialCalls.Text)
            {
                return Results.NotFound();
            }

            if ((request.Text?.Length ?? 0) > 1000)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = ["At most 1000 characters."] });
            }

            if (!trials.Post(id, request.Text, request.Typing))
            {
                // The run is over (or the server restarted under it): close it so the screen stops waiting.
                await trials.EndAsync(id, cancellationToken);
                await orchestrator.EndAsync(id, cancellationToken);
                return Results.Conflict(new { detail = "Проверка закончилась. Начните новую." });
            }

            return Results.NoContent();
        });
    }

    /// <summary>The length of a PCM16 mono WAV made here, from its header, in seconds.</summary>
    private static string WavSeconds(string path)
    {
        using var file = File.OpenRead(path);
        Span<byte> header = stackalloc byte[44];
        if (file.Read(header) < 44)
        {
            return "0";
        }

        var rate = BitConverter.ToInt32(header[24..28]);
        var bytes = file.Length - 44;
        return rate > 0 ? (bytes / 2.0 / rate).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "0";
    }

    private static string ChooseEngine(string? requested, CallEngineOptions engine, GeminiLiveOptions gemini)
    {
        if (string.IsNullOrWhiteSpace(requested))
        {
            return engine.EffectiveEngine(gemini);
        }

        return CallEngineOptions.Normalize(requested) == CallEngineOptions.GeminiLive && gemini.IsConfigured
            ? CallEngineOptions.GeminiLive
            : CallEngineOptions.ConversationRelay;
    }
}
