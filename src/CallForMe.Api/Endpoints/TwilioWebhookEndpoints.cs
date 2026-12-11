using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.IO;
using CallForMe.Api.Contracts;
using CallForMe.Api.Hubs;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.CallHelpers;

namespace CallForMe.Api.Endpoints;

public static class TwilioWebhookEndpoints
{
    public static void MapTwilioWebhookEndpoints(this WebApplication app)
    {
        app.MapPost("/twilio/voice", async (
            HttpRequest request,
            ICallRepository repository,
            TwilioRequestValidator validator,
            IOptionsMonitor<TwilioOptions> options,
            IOptionsMonitor<CallEngineOptions> engine,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            IUserRepository users,
            CancellationToken cancellationToken) =>
        {
            var form = await request.ReadFormAsync(cancellationToken);
            if (!validator.IsValid(request, form))
            {
                return Results.Unauthorized();
            }

            if (!Guid.TryParse(request.Query["callId"], out var callId))
            {
                return Results.BadRequest("Missing callId.");
            }

            var call = await repository.GetAsync(callId, cancellationToken);
            if (call is null)
            {
                return Results.NotFound();
            }

            // The engine the call was started on (a voice trial may pick one); older calls follow the setting.
            var callEngine = call.Engine ?? engine.CurrentValue.EffectiveEngine(gemini.CurrentValue);
            if (callEngine == CallEngineOptions.GeminiLive && gemini.CurrentValue.IsConfigured)
            {
                return Results.Text(MediaStreamTwiml.Create(call, options.CurrentValue), "application/xml", Encoding.UTF8);
            }

            var userVoice = call.UserId is { } userId ? await users.GetVoiceAsync(userId, cancellationToken) : null;
            var xml = TwimlFactory.CreateConversationRelay(call, options.CurrentValue, userVoice);
            return Results.Text(xml, "application/xml", Encoding.UTF8);
        });

        app.MapPost("/twilio/status", async (
            HttpRequest request,
            ICallRepository repository,
            TwilioRequestValidator validator,
            ConversationOrchestrator orchestrator,
            CallBillingService billing,
            TwilioCostRefreshService costRefresh,
            UnansweredCallRefund refund,
            PushService push,
            Microsoft.AspNetCore.SignalR.IHubContext<CallHub> hub,
            ILoggerFactory loggers,
            CancellationToken cancellationToken) =>
        {
            var form = await request.ReadFormAsync(cancellationToken);
            if (!validator.IsValid(request, form))
            {
                return Results.Unauthorized();
            }

            if (!Guid.TryParse(request.Query["callId"], out var callId))
            {
                return Results.BadRequest("Missing callId.");
            }

            var status = form["CallStatus"].ToString();
            var sid = form["CallSid"].ToString();
            long? duration = long.TryParse(form["CallDuration"], out var parsedDuration) ? parsedDuration : null;
            // What Twilio itself says about the call, to set beside the way its media stream ended: a call that stops
            // after a few seconds was either hung up by the other side or lost on our side, and the transcript alone
            // cannot tell which. The SIP code is sent only for calls that failed.
            loggers.CreateLogger("TwilioStatus").LogInformation(
                "Twilio status of call {CallId} ({CallSid}): {Status}, duration {Duration} s, SIP code {SipCode}, message number {Sequence}.",
                callId, sid, status, duration?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none",
                form["SipResponseCode"].ToString() is { Length: > 0 } sipCode ? sipCode : "none",
                form["SequenceNumber"].ToString() is { Length: > 0 } sequence ? sequence : "none");
            var justEnded = false;
            var call = await repository.MutateAsync(callId, stored =>
            {
                var now = DateTimeOffset.UtcNow;
                var mapped = TwilioStatusMapper.Map(status);
                var wasLive = IsLiveStatus(stored.Status);
                // Webhooks can arrive late or out of order: never reopen a finished call or step backwards.
                if (IsLiveStatus(stored.Status) && (!IsLiveStatus(mapped) || StatusRank(mapped) >= StatusRank(stored.Status)))
                {
                    stored.Status = mapped;
                }

                if (!IsLiveStatus(stored.Status))
                {
                    stored.Agent.Phase = CallPhase.Ended;
                    stored.Agent.PendingQuestion = null;
                }

                if (!string.IsNullOrWhiteSpace(sid))
                {
                    stored.TwilioCallSid = sid;
                }

                if (stored.Status == CallStatus.Ringing)
                {
                    stored.RingingAt ??= now;
                }
                else if (stored.Status == CallStatus.InProgress)
                {
                    stored.AnsweredAt ??= now;
                }
                else if (!IsLiveStatus(stored.Status))
                {
                    stored.CompletedAt ??= now;
                }

                AddTerminalStatusMessage(stored, now);

                if (ShouldClearCallError(stored.Status))
                {
                    stored.Error = null;
                }

                stored.DurationSeconds = duration ?? stored.DurationSeconds;
                stored.Usage = CallUsageMetrics.From(stored);
                if (!IsLiveStatus(stored.Status))
                {
                    stored.Billing = billing.Calculate(stored);
                }

                justEnded = wasLive && !IsLiveStatus(stored.Status);
                stored.UpdatedAt = now;
            }, cancellationToken);

            if (call is null)
            {
                return Results.NotFound();
            }

            if (justEnded)
            {
                push.NotConnected(call);
            }

            if (UnansweredCallRefund.ShouldRefund(call))
            {
                // Nobody picked up: the prepaid first minute goes back.
                await refund.RefundIfUnansweredAsync(call.Id, cancellationToken);
            }
            else if (UnansweredCallRefund.ShouldSettleSeconds(call))
            {
                // Billed per second: the unused part of the last prepaid minute goes back.
                await refund.SettleSecondsAsync(call.Id, cancellationToken);
            }

            if (call.UserId is { } ownerId)
            {
                await hub.Clients.Group(CallHub.UserGroupName(ownerId)).SendAsync("CallUpdated", call, cancellationToken);
            }

            if (!IsLiveStatus(call.Status))
            {
                costRefresh.Queue(call.Id);
            }

            if (call.Status == CallStatus.Completed)
            {
                await orchestrator.EnsureSummaryAsync(call.Id, cancellationToken);
            }

            return Results.NoContent();
        });

        app.Map(MediaStreamProtocol.Path, HandleMediaStreamAsync);

        app.Map("/twilio/conversation-relay", async context =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            var validator = context.RequestServices.GetRequiredService<TwilioRequestValidator>();
            if (!validator.IsValidWebSocket(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var socket = await context.WebSockets.AcceptWebSocketAsync();
            var registry = context.RequestServices.GetRequiredService<ActiveRelayRegistry>();
            var orchestrator = context.RequestServices.GetRequiredService<ConversationOrchestrator>();
            var agents = context.RequestServices.GetRequiredService<CallAgentManager>();
            var relayLogger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ConversationRelay");
            var relayHub = context.RequestServices.GetRequiredService<Microsoft.AspNetCore.SignalR.IHubContext<CallHub>>();
            Guid? callId = null;
            CallAgentSession? session = null;
            var buffer = new byte[32 * 1024];

            try
            {
                while (socket.State == WebSocketState.Open)
                {
                    using var message = new MemoryStream();
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await socket.ReceiveAsync(buffer, context.RequestAborted);
                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed", context.RequestAborted);
                            return;
                        }

                        message.Write(buffer, 0, result.Count);
                    } while (!result.EndOfMessage);

                    // The loop only listens and forwards: the agent session does the thinking, so a slow or
                    // failed AI request can never block the line or drop the call.
                    try
                    {
                        using var document = JsonDocument.Parse(message.ToArray());
                        var root = document.RootElement;
                        var type = root.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : null;

                        if (type == "setup")
                        {
                            callId = ConversationRelayMessageParser.GetCallId(root);
                            if (callId is not null)
                            {
                                registry.Register(callId.Value, socket);
                                await orchestrator.MarkConnectedAsync(callId.Value, context.RequestAborted);
                                session = agents.Start(callId.Value);
                            }
                        }
                        else if (session is null)
                        {
                            continue;
                        }
                        else if (type == "prompt")
                        {
                            var text = ConversationRelayMessageParser.GetVoicePrompt(root);
                            if (!string.IsNullOrWhiteSpace(text))
                            {
                                var final = ConversationRelayMessageParser.IsFinal(root);
                                session.Post(final ? AgentSignal.Final(text) : AgentSignal.Partial(text));
                                if (!final && callId is { } liveCallId)
                                {
                                    // Words as they are being said, so the screen fills in live instead of jumping a sentence at a time.
                                    _ = relayHub.Clients.Group(CallHub.GroupName(liveCallId))
                                        .SendAsync("RemotePartial", new { callId = liveCallId, text }, context.RequestAborted);
                                }
                            }
                        }
                        else if (type == "interrupt")
                        {
                            session.Post(AgentSignal.Interrupted(ConversationRelayMessageParser.GetHeardUntilInterrupt(root)));
                        }
                        else if (type == "dtmf")
                        {
                            var digit = ConversationRelayMessageParser.GetDigit(root);
                            if (!string.IsNullOrWhiteSpace(digit))
                            {
                                session.Post(AgentSignal.Digit(digit));
                            }
                        }
                        else if (type == "error")
                        {
                            relayLogger.LogWarning("ConversationRelay error for call {CallId}: {Message}", callId, root.GetRawText());
                        }
                    }
                    catch (JsonException exception)
                    {
                        relayLogger.LogWarning(exception, "Ignored a malformed ConversationRelay message for call {CallId}.", callId);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (WebSocketException exception)
            {
                relayLogger.LogInformation(exception, "ConversationRelay socket closed for call {CallId}.", callId);
            }
            finally
            {
                if (callId is not null)
                {
                    if (session is not null)
                    {
                        agents.Stop(callId.Value, session);
                    }

                    registry.Unregister(callId.Value, socket);
                }
            }
        });
    }

    /// <summary>
    /// The Gemini Live engine's line: a bidirectional Twilio Media Stream. Each call's audio goes through its own
    /// <see cref="GeminiCallBridge"/>; this loop only reads Twilio's messages and hands them over.
    /// </summary>
    private static async Task HandleMediaStreamAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var services = context.RequestServices;
        var twilio = services.GetRequiredService<IOptionsMonitor<TwilioOptions>>().CurrentValue;
        // A signature, when Twilio sends one, must be right; the per-call token in the start message is always checked.
        if (!string.IsNullOrEmpty(context.Request.Headers["x-twilio-signature"].ToString()) &&
            !services.GetRequiredService<TwilioRequestValidator>().IsValidWebSocket(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("GeminiLive");
        var registry = services.GetRequiredService<GeminiBridgeRegistry>();
        var socket = await context.WebSockets.AcceptWebSocketAsync();
        var sink = new WebSocketMediaSink(socket);
        GeminiCallBridge? bridge = null;
        var buffer = new byte[16 * 1024];
        // How the line went away. Twilio sends "stop" when the call itself is over (the other side hung up, or the call
        // was ended through Twilio); a socket that closes without it was lost between Twilio and this server. Both
        // used to look the same afterwards, as "the other side hung up".
        var ending = "the socket was no longer open";
        var openedAt = DateTimeOffset.UtcNow;
        long audioFrames = 0;
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                using var message = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(buffer, context.RequestAborted);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        ending = $"Twilio closed the socket without a stop message ({result.CloseStatus?.ToString() ?? "no status"})";
                        return;
                    }

                    message.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                MediaStreamEvent streamEvent;
                try
                {
                    streamEvent = MediaStreamProtocol.Parse(message.ToArray());
                }
                catch (Exception exception) when (exception is JsonException or FormatException)
                {
                    logger.LogWarning("Ignored a malformed Media Streams message: {Error}", exception.GetType().Name);
                    continue;
                }

                switch (streamEvent.Kind)
                {
                    case MediaStreamEventKind.Start when bridge is null:
                        bridge = await StartBridgeAsync(context, streamEvent, sink, twilio, logger);
                        if (bridge is null)
                        {
                            ending = "the stream was refused";
                            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Unknown call", context.RequestAborted);
                            return;
                        }

                        registry.Register(bridge);
                        break;
                    case MediaStreamEventKind.Media when bridge is not null:
                        audioFrames++;
                        await bridge.OnPhoneAudioAsync(streamEvent.Audio ?? []);
                        break;
                    case MediaStreamEventKind.Mark when bridge is not null:
                        await bridge.OnPhoneMarkAsync(streamEvent.MarkName);
                        break;
                    case MediaStreamEventKind.Dtmf when bridge is not null:
                        await bridge.OnPhoneDigitAsync(streamEvent.Digit);
                        break;
                    case MediaStreamEventKind.Stop:
                        ending = "Twilio sent stop";
                        return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            ending = "the request was aborted";
        }
        catch (WebSocketException exception)
        {
            ending = $"socket error {exception.WebSocketErrorCode}";
            logger.LogInformation("Media stream closed for call {CallId}: {Error}", bridge?.CallId, exception.WebSocketErrorCode);
        }
        catch (Exception exception)
        {
            // Anything else is a fault of ours that takes the line down with it: it must not pass for a hang-up.
            ending = $"failed with {exception.GetType().Name}";
            logger.LogError(exception, "Media stream of call {CallId} failed.", bridge?.CallId);
        }
        finally
        {
            if (bridge is not null)
            {
                var stopping = services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested;
                var closedAt = DateTimeOffset.UtcNow;
                logger.LogInformation(
                    "Media stream of call {CallId} ended after {Seconds} s: {Ending}; {Frames} audio frames received, server stopping: {Stopping}.",
                    bridge.CallId, (closedAt - openedAt).TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), ending, audioFrames, stopping);
                bridge.Trace.Add(closedAt, $"line closed: {ending}{(stopping ? " (the server is stopping)" : "")}");
                registry.Unregister(bridge);
                await bridge.DisposeAsync();
                try
                {
                    await context.RequestServices.GetRequiredService<CallTraceStore>().SaveAsync(bridge.CallId, bridge.Trace.ToString());
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning("The timeline of call {CallId} was not saved: {Error}", bridge.CallId, exception.Message);
                }

                if (bridge.Recording is { } recording)
                {
                    await recording.SaveAsync(bridge.CallId, logger);
                }
            }
        }
    }

    private static async Task<GeminiCallBridge?> StartBridgeAsync(
        HttpContext context,
        MediaStreamEvent start,
        IMediaStreamSink sink,
        TwilioOptions twilio,
        ILogger logger)
    {
        var services = context.RequestServices;
        var parameters = start.Parameters ?? new Dictionary<string, string>();
        if (!parameters.TryGetValue(MediaStreamProtocol.CallIdParameter, out var rawId) ||
            !Guid.TryParse(rawId, out var callId) ||
            string.IsNullOrEmpty(start.StreamSid))
        {
            logger.LogWarning("Media stream started without a call id.");
            return null;
        }

        if (twilio.IsConfigured &&
            !MediaStreamProtocol.IsValidToken(callId, parameters.GetValueOrDefault(MediaStreamProtocol.TokenParameter), twilio.AuthToken))
        {
            logger.LogWarning("Media stream for call {CallId} had a wrong token.", callId);
            return null;
        }

        var orchestrator = services.GetRequiredService<ConversationOrchestrator>();
        // Picked up: the same moment ConversationRelay's "setup" marks today. Billing counts from AnsweredAt.
        var call = await orchestrator.MarkConnectedAsync(callId, context.RequestAborted);
        if (call is null)
        {
            return null;
        }

        var hub = services.GetRequiredService<IHubContext<CallHub>>();
        var gemini = services.GetRequiredService<IOptionsMonitor<GeminiLiveOptions>>().CurrentValue;
        // The voice the user picked in their account, when it is one of Gemini's.
        var userVoice = call.UserId is { } userId
            ? await services.GetRequiredService<IUserRepository>().GetVoiceAsync(userId, context.RequestAborted)
            : null;
        if (GeminiVoices.IsUserChoice(userVoice))
        {
            gemini = gemini.WithVoice(userVoice!);
        }
        var bridge = new GeminiCallBridge(callId, start.StreamSid, sink, new GeminiBridgeServices(
            services.GetRequiredService<IGeminiLiveConnector>(),
            orchestrator,
            services.GetRequiredService<ICallBrain>(),
            services.GetRequiredService<ICallHangup>(),
            gemini,
            services.GetRequiredService<IOptionsMonitor<CallAgentOptions>>().CurrentValue,
            (id, text, ct) => hub.Clients.Group(CallHub.GroupName(id)).SendAsync("RemotePartial", new { callId = id, text }, ct),
            logger,
            (pcm, ct) => GeminiLanguageDetector.DetectAsync(pcm, gemini, ct),
            (id, usage, ct) => services.GetRequiredService<CallCostLedger>().SetGeminiAsync(id, usage, gemini.ModelOrDefault, ct)));
        if (call.TestMode == TrialCalls.Voice)
        {
            bridge.Recording = new TrialRecording();
        }

        bridge.Start();
        return bridge;
    }
}
