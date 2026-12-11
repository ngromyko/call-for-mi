using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.CallHelpers;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

public static class CallEndpoints
{
    internal const int MaxParallelCalls = 10;

    internal static bool IsLiveStatus(CallStatus status) =>
        status is CallStatus.Created or CallStatus.Queued or CallStatus.Calling or CallStatus.Ringing or CallStatus.InProgress;

    // Not enough balance for a minute. The site words this in the visitor's language and currency from
    // "code" and "price" (in credits); the Russian detail is only for clients that read nothing else.
    internal static IResult BalanceRequired(decimal price, string detail) =>
        Results.Problem(
            title: "Balance required",
            detail: detail,
            statusCode: StatusCodes.Status402PaymentRequired,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = "balance_required",
                ["price"] = price
            });

    public static void MapCallEndpoints(this WebApplication app)
    {
        app.MapGet("/api/calls", async (HttpContext context, ICallRepository repository, CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return UserRequired();
            }

            return Results.Ok(await repository.ListForUserAsync(userId.Value, cancellationToken));
        });

        app.MapGet("/api/calls/{id:guid}", async (Guid id, HttpContext context, ICallRepository repository, CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return UserRequired();
            }

            var call = await repository.GetAsync(id, cancellationToken);
            return call is null || !CanAccessCall(call, userId) ? Results.NotFound() : Results.Ok(call);
        });

        app.MapPost("/api/calls", async (
            CreateCallRequest request,
            HttpContext context,
            ICallRepository repository,
            IBillingRepository billing,
            FreeCalls freeCalls,
            TwilioCallService twilio,
            CallAgentManager agents,
            ConversationOrchestrator orchestrator,
            ILoggerFactory loggerFactory,
            IOptionsMonitor<AiOptions> ai,
            CallMinuteBillingService minuteBilling,
            IOptionsMonitor<CallEngineOptions> engine,
            IOptionsMonitor<GeminiLiveOptions> geminiOptions,
            IOptionsMonitor<CallAgentOptions> agentOptions,
            CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return UserRequired();
            }

            // People type numbers as they see them: with spaces, without "+", without the country code.
            // A number with no country code is taken to be in the country this user called last.
            var userCalls = await repository.ListForUserAsync(userId.Value, cancellationToken);
            var lastCall = userCalls.FirstOrDefault();

            // An assistant told to "call twenty shops" must not open twenty paid lines at once. Calls stuck in a live
            // status for hours (a lost webhook) do not count.
            var liveCalls = userCalls.Count(call => IsLiveStatus(call.Status) && call.CreatedAt > DateTimeOffset.UtcNow.AddHours(-2));
            if (liveCalls >= MaxParallelCalls)
            {
                return Results.Problem(
                    title: "Too many calls at once",
                    detail: $"Сейчас идёт {liveCalls} звонка: одновременно можно не больше {MaxParallelCalls}. Дождитесь, пока один закончится.",
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            if (PhoneNumbers.Normalize(request.PhoneNumber, CallLanguages.CountryCode(lastCall?.PhoneNumber)) is { } phoneNumber)
            {
                request = request with { PhoneNumber = phoneNumber };
            }

            var errors = RequestValidation.Validate(request, agentOptions.CurrentValue);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var balanceClientId = BalanceClientId(userId.Value);
            var balance = await billing.GetBalanceAsync(balanceClientId, cancellationToken);
            var minutePrice = CallPricing.PerMinuteFor(request.PhoneNumber);
            // An account's free first call needs no balance, to any destination.
            if (balance.Balance < minutePrice && await freeCalls.AvailableSecondsAsync(userId.Value, cancellationToken) <= 0)
            {
                return BalanceRequired(minutePrice, $"Одна минута стоит {minutePrice:0.00} USD. Пополните баланс, чтобы начать звонок.");
            }

            if (!twilio.IsConfigured)
            {
                return Results.Problem(
                    title: "Twilio is not configured",
                    detail: "Set Twilio:Enabled=true, AccountSid, AuthToken, FromNumber, and PublicBaseUrl to start real calls.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            if (!ai.CurrentValue.IsConfigured)
            {
                return Results.Problem(
                    title: "AI is not configured",
                    detail: "Set AI:Enabled=true and AI:ApiKey to translate and answer real calls.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var call = new CallSession
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                DisplayName = CreateDisplayName(request.DisplayName, request.Prompt),
                NamedByUser = !string.IsNullOrWhiteSpace(request.DisplayName),
                PhoneNumber = request.PhoneNumber.Trim(),
                Prompt = request.Prompt.Trim(),
                Context = CallContext.Clean(request.Context),
                Language = NormalizeCallLanguage(request.Language, request.PhoneNumber),
                LanguageByUser = !string.IsNullOrWhiteSpace(request.Language) &&
                    !request.Language.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase),
                UserLanguage = CleanUserLanguage(request.UserLanguage),
                AutoPilot = request.AutoPilot,
                RecordingConsentConfirmed = request.RecordingConsentConfirmed,
                Engine = engine.CurrentValue.EffectiveEngine(geminiOptions.CurrentValue),
                MaxMinutes = request.MaxMinutes,
                MaxHoldMinutes = request.MaxHoldMinutes,
                // "auto" is the default behaviour, so it is not stored.
                Voicemail = CallLimits.NormalizeVoicemail(request.Voicemail) is { } voicemail && voicemail != CallLimits.VoicemailAuto ? voicemail : null,
                Status = CallStatus.Queued,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            };

            // The account's free first call is taken here, in one statement: of two calls started at once only one is
            // free. Nothing is prepaid for it; any other call pays its first minute now.
            var freeSeconds = await freeCalls.TryTakeAsync(userId.Value, call.Id, cancellationToken);
            if (freeSeconds > 0)
            {
                call.FreeSeconds = freeSeconds;
            }
            else
            {
                var debit = await billing.DebitBalanceAsync(balanceClientId, minutePrice, cancellationToken);
                if (debit.Balance is null)
                {
                    return BalanceRequired(minutePrice, debit.Error ?? $"Одна минута стоит {minutePrice:0.00} USD.");
                }
            }

            // A call that never started gives back what it took: the free call, or the prepaid minute.
            async Task UndoStartAsync()
            {
                if (freeSeconds > 0)
                {
                    await freeCalls.GiveBackAsync(userId.Value, call.Id, CancellationToken.None);
                }
                else
                {
                    await billing.CreditBalanceAsync(balanceClientId, minutePrice, CancellationToken.None);
                }
            }

            try
            {
                await repository.CreateAsync(call, cancellationToken);
            }
            catch
            {
                await UndoStartAsync();
                throw;
            }

            // The first minute is paid above (or free); from here the call is charged minute by minute.
            minuteBilling.Track(call.Id);

            try
            {
                var sid = await twilio.StartCallAsync(call, cancellationToken);
                call = (await repository.MutateAsync(call.Id, stored =>
                {
                    stored.TwilioCallSid = sid;
                    // The status webhook may already have moved the call further along.
                    if (stored.Status is CallStatus.Queued or CallStatus.Created)
                    {
                        stored.Status = CallStatus.Calling;
                    }

                    stored.Error = null;
                    stored.UpdatedAt = DateTimeOffset.UtcNow;
                }, cancellationToken))!;
                // The opening line is written ahead only for the text engine; Gemini Live speaks for itself.
                if (call.Engine == CallEngineOptions.ConversationRelay)
                {
                    agents.PrepareOpening(call);
                }
            }
            catch (TwilioApiException exception)
            {
                await UndoStartAsync();
                await repository.MutateAsync(call.Id, stored =>
                {
                    stored.PrepaidRefundedAt ??= DateTimeOffset.UtcNow;
                    stored.Status = CallStatus.Failed;
                    stored.Error = exception.Message;
                    stored.UpdatedAt = DateTimeOffset.UtcNow;
                }, cancellationToken);

                return Results.Problem(
                    title: "Twilio call failed",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status400BadRequest);
            }
            catch (Exception exception)
            {
                await UndoStartAsync();
                await repository.MutateAsync(call.Id, stored =>
                {
                    stored.PrepaidRefundedAt ??= DateTimeOffset.UtcNow;
                    stored.Status = CallStatus.Failed;
                    stored.Error = exception.Message;
                    stored.UpdatedAt = DateTimeOffset.UtcNow;
                }, cancellationToken);
                throw;
            }

            if (string.IsNullOrWhiteSpace(request.DisplayName))
            {
                // Nobody named the call: the AI names it from the goal, the way chat apps title a conversation.
                var unnamed = call;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                        await orchestrator.NameCallAsync(unnamed, timeout.Token);
                    }
                    catch (Exception exception)
                    {
                        loggerFactory.CreateLogger("CallNaming").LogWarning(exception, "Could not name call {CallId}.", unnamed.Id);
                    }
                });
            }

            return Results.Created($"/api/calls/{call.Id}", call);
        });

        // A document for the call's context: the browser sends the file's bytes, gets back its text and keeps it with
        // the form. Nothing is stored here; the text reaches the call only when the user places it.
        app.MapPost("/api/calls/context-file", async (HttpContext context, ILoggerFactory loggerFactory, CancellationToken cancellationToken) =>
        {
            if (CurrentUserId(context) is null)
            {
                return UserRequired();
            }

            var name = Uri.UnescapeDataString(context.Request.Headers["X-File-Name"].ToString()).Trim();
            name = Path.GetFileName(name);
            if (name.Length is 0 or > 200 || !CallContext.IsSupported(name))
            {
                return Results.Problem(title: "Unsupported file", detail: "unsupported", statusCode: StatusCodes.Status415UnsupportedMediaType);
            }

            if (context.Request.ContentLength is > CallContext.MaxFileBytes)
            {
                return Results.Problem(title: "File too large", detail: "too_large", statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > CallContext.MaxFileBytes)
                {
                    return Results.Problem(title: "File too large", detail: "too_large", statusCode: StatusCodes.Status413PayloadTooLarge);
                }
            }

            try
            {
                var (text, truncated) = CallContext.Extract(buffer.ToArray(), name);
                if (text.Length == 0)
                {
                    // A scanned PDF holds pictures of pages, not text.
                    return Results.Problem(title: "No text", detail: "no_text", statusCode: StatusCodes.Status422UnprocessableEntity);
                }

                return Results.Ok(new { name, text, truncated });
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                loggerFactory.CreateLogger("CallContext").LogWarning(exception, "Could not read an attached file.");
                return Results.Problem(title: "Unreadable file", detail: "unreadable", statusCode: StatusCodes.Status422UnprocessableEntity);
            }
        });

        // "Find places and call them all": the AI searches the web and returns places with phone numbers.
        // Nothing is called here; the client shows the list and starts ordinary calls for the places the user keeps.
        app.MapPost("/api/place-search", async (
            PlaceSearchRequest request,
            HttpContext context,
            IBillingRepository billing,
            FreeCalls freeCalls,
            AiConversationService aiService,
            IOptionsMonitor<AiOptions> ai,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return UserRequired();
            }

            var query = (request.Query ?? "").Trim();
            if (query.Length is < 10 or > 600)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["query"] = ["Describe what to find and what to ask, in 10 to 600 characters."]
                });
            }

            if (!ai.CurrentValue.IsConfigured)
            {
                return Results.Problem(title: "AI is not configured", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            // A search costs the service money, so it is for accounts that can make at least one call:
            // with credits for a minute, or with their free first call still waiting.
            var balance = await billing.GetBalanceAsync(BalanceClientId(userId.Value), cancellationToken);
            if (balance.Balance < CallPrice && await freeCalls.AvailableSecondsAsync(userId.Value, cancellationToken) <= 0)
            {
                return BalanceRequired(CallPrice, $"Одна минута стоит {CallPrice:0.00} USD. Пополните баланс, чтобы искать и звонить.");
            }

            if (!PlaceSearchThrottle.TryEnter(userId.Value))
            {
                return Results.Problem(title: "Too many searches", detail: "Подождите несколько секунд и повторите поиск.", statusCode: StatusCodes.Status429TooManyRequests);
            }

            try
            {
                var language = CleanUserLanguage(request.UserLanguage);
                // At most 40 places to skip, each cut to a sane length: it goes into the prompt.
                var skip = (request.Skip ?? [])
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Select(item => item.Trim().Length > 160 ? item.Trim()[..160] : item.Trim())
                    .Take(40)
                    .ToList();
                var found = await aiService.FindPlacesAsync(query, language, cancellationToken, skip);
                return Results.Ok(found ?? new AiPlaceSearch("", []));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                loggerFactory.CreateLogger("PlaceSearch").LogWarning(exception, "Place search failed.");
                return Results.Problem(title: "Search failed", detail: "Поиск не удался. Попробуйте ещё раз.", statusCode: StatusCodes.Status502BadGateway);
            }
        });

        app.MapPost("/api/calls/{id:guid}/messages", async (
            Guid id,
            HttpContext context,
            SendMessageRequest request,
            ICallRepository repository,
            ConversationOrchestrator orchestrator,
            CallAgentManager agents,
            GeminiBridgeRegistry gemini,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Text))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["text"] = ["Message text is required."]
                });
            }

            if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
            {
                return Results.NotFound();
            }

            if (gemini.TryGet(id, out var bridge))
            {
                // Gemini Live speaks for itself: the typed text goes to the model, which says it on the line.
                var live = await repository.GetAsync(id, cancellationToken);
                if (live is null)
                {
                    return Results.NotFound();
                }

                await bridge.SendUserMessageAsync(request.Text.Trim(), request.SpokenText?.Trim(), live.AutoPilot, cancellationToken);
                return Results.Ok(live);
            }

            var call = await orchestrator.SendOperatorMessageAsync(
                id,
                request.Text.Trim(),
                request.SpokenText?.Trim(),
                cancellationToken);
            if (call is not null)
            {
                var spoken = call.Transcript.LastOrDefault(entry => entry.Source == "operator")?.Text ?? request.Text;
                agents.Post(id, AgentSignal.OperatorSpoke(spoken));
            }

            return call is null ? Results.NotFound() : Results.Ok(call);
        });

        // A secret code (identifier, PIN, phone-banking code) typed by the user. It goes to the line as keypad tones
        // and is held only in memory for that moment: it is not stored, logged or shown to the AI.
        app.MapPost("/api/calls/{id:guid}/secret-digits", async (
            Guid id,
            HttpContext context,
            SendSecretDigitsRequest request,
            ICallRepository repository,
            ActiveRelayRegistry line,
            CallAgentManager agents,
            GeminiBridgeRegistry gemini,
            CancellationToken cancellationToken) =>
        {
            var digits = new string((request.Digits ?? "").Where(ch => !char.IsWhiteSpace(ch) && ch != '-').ToArray());
            if (digits.Length is 0 or > 32 || digits.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('*' or '#')))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["digits"] = ["Только цифры, * и #, не больше 32 знаков."]
                });
            }

            if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
            {
                return Results.NotFound();
            }

            if (gemini.TryGet(id, out var bridge))
            {
                await bridge.SendSecretDigitsAsync(digits, cancellationToken);
                return Results.Ok(new { sent = true });
            }

            if (!line.IsConnected(id))
            {
                return Results.Conflict(new { message = "Звонок уже не на линии." });
            }

            agents.Post(id, AgentSignal.SecretDigits(digits));
            return Results.Ok(new { sent = true });
        });

        app.MapPost("/api/calls/{id:guid}/autopilot", async (
            Guid id,
            HttpContext context,
            SetAutoPilotRequest request,
            ICallRepository repository,
            ConversationOrchestrator orchestrator,
            GeminiBridgeRegistry gemini,
            CancellationToken cancellationToken) =>
        {
            if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
            {
                return Results.NotFound();
            }

            var call = await orchestrator.SetAutoPilotAsync(id, request.Enabled, cancellationToken);
            if (call is not null && gemini.TryGet(id, out var bridge))
            {
                await bridge.AutoPilotChangedAsync(request.Enabled, cancellationToken);
            }

            return call is null ? Results.NotFound() : Results.Ok(call);
        });

        app.MapPost("/api/calls/{id:guid}/end", async (
            Guid id,
            HttpContext context,
            ICallRepository repository,
            ConversationOrchestrator orchestrator,
            TwilioCallService twilio,
            TwilioCostRefreshService costRefresh,
            TrialCalls trials,
            CancellationToken cancellationToken) =>
        {
            if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
            {
                return Results.NotFound();
            }

            // Written before the line drops, so the call engine knows the hang-up was the user's, not the other side's.
            if (await repository.GetAsync(id, cancellationToken) is { Status: CallStatus.Ringing or CallStatus.InProgress })
            {
                await orchestrator.AddSystemAsync(id, "Вы завершили звонок.", AgentSources.UserHangup, cancellationToken);
            }

            // A typed trial has no phone line: closing its pretend line stops the assistant.
            await trials.EndAsync(id, cancellationToken);
            var call = await orchestrator.EndAsync(id, cancellationToken);
            if (call is null)
            {
                return Results.NotFound();
            }

            try
            {
                await twilio.EndCallAsync(call, cancellationToken);
            }
            catch (TwilioApiException exception) when (IsAlreadyEndedTwilioError(exception))
            {
            }
            costRefresh.Queue(call.Id);
            return Results.Ok(call);
        });

        app.MapPost("/api/calls/{id:guid}/summary", async (
            Guid id,
            HttpContext context,
            ICallRepository repository,
            ConversationOrchestrator orchestrator,
            CancellationToken cancellationToken) =>
        {
            if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
            {
                return Results.NotFound();
            }

            var call = await orchestrator.EnsureSummaryAsync(id, cancellationToken);
            return call is null ? Results.NotFound() : Results.Ok(call);
        });

        app.MapPost("/api/calls/{id:guid}/hide", async (
            Guid id,
            HttpContext context,
            ICallRepository repository,
            CancellationToken cancellationToken) =>
        {
            if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
            {
                return Results.NotFound();
            }

            var call = await repository.MutateAsync(id, stored =>
            {
                stored.Hidden = true;
                stored.UpdatedAt = DateTimeOffset.UtcNow;
            }, cancellationToken);
            return call is null ? Results.NotFound() : Results.NoContent();
        });
    }
}
