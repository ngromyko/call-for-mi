using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.IO;
using CallForMe.Api.Contracts;
using CallForMe.Api.Hubs;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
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
}
