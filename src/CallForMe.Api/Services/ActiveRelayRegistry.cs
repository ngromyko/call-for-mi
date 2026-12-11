using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public sealed class ActiveRelayRegistry(IOptions<TwilioOptions> options) : ICallLine
{
    private readonly ConcurrentDictionary<Guid, RelayConnection> _connections = new();
    private readonly ConcurrentDictionary<Guid, bool> _protected = new();
    private readonly ConcurrentDictionary<Guid, SimulatedLine> _simulated = new();

    /// <summary>
    /// A typed trial run: there is no phone line, the user types the other side's words. What the assistant
    /// says is already written to the transcript by the orchestrator, so speech needs no line; digits and
    /// hanging up are handed to the trial run's own handlers.
    /// </summary>
    public void RegisterSimulated(Guid callId, Func<string, Task> onDigits, Func<Task> onEnd) =>
        _simulated[callId] = new SimulatedLine(onDigits, onEnd);

    public bool IsSimulated(Guid callId) => _simulated.ContainsKey(callId);

    /// <summary>Phone calls on the line right now (typed trial runs have no line).</summary>
    public int Count => _connections.Count;

    public void Register(Guid callId, WebSocket socket) =>
        _connections.AddOrUpdate(callId, _ => new RelayConnection(socket), (_, previous) =>
        {
            previous.Dispose();
            return new RelayConnection(socket);
        });

    public void Unregister(Guid callId, WebSocket socket)
    {
        if (_connections.TryGetValue(callId, out var connection) && ReferenceEquals(connection.Socket, socket))
        {
            _connections.TryRemove(callId, out _);
            _protected.TryRemove(callId, out _);
            connection.Dispose();
        }
    }

    public Task<bool> SendTextAsync(Guid callId, string text, CancellationToken cancellationToken) =>
        _simulated.ContainsKey(callId) ? Task.FromResult(true) : SendAsync(callId, new
        {
            type = "text",
            token = text,
            last = true,
            interruptible = !_protected.TryRemove(callId, out _),
            preemptible = true
        }, cancellationToken);

    public void ProtectNextSpeech(Guid callId) => _protected[callId] = true;

    /// <summary>Presses keypad digits on the call (IVR menus). Allowed: 0-9, #, *, and "w" for a half-second pause.</summary>
    public async Task<bool> SendDigitsAsync(Guid callId, string digits, CancellationToken cancellationToken)
    {
        if (_simulated.TryGetValue(callId, out var simulated))
        {
            await simulated.OnDigits(digits);
            return true;
        }

        return await SendAsync(callId, new { type = "sendDigits", digits }, cancellationToken);
    }

    /// <summary>Ends the ConversationRelay session; Twilio then finishes the call.</summary>
    public async Task<bool> SendEndAsync(Guid callId, CancellationToken cancellationToken)
    {
        if (_simulated.TryRemove(callId, out var simulated))
        {
            await simulated.OnEnd();
            return true;
        }

        return await SendAsync(callId, new { type = "end" }, cancellationToken);
    }

    /// <summary>Moves speech recognition and the voice to another language declared for the call.</summary>
    public Task<bool> SendLanguageAsync(Guid callId, string language, CancellationToken cancellationToken) =>
        _simulated.ContainsKey(callId) ? Task.FromResult(true)
        : options.Value.LanguageSwitching
            ? SendAsync(callId, new { type = "language", ttsLanguage = language, transcriptionLanguage = language }, cancellationToken)
            : Task.FromResult(false);

    public bool IsConnected(Guid callId) =>
        _simulated.ContainsKey(callId) ||
        _connections.TryGetValue(callId, out var connection) && connection.Socket.State == WebSocketState.Open;

    private async Task<bool> SendAsync(Guid callId, object message, CancellationToken cancellationToken)
    {
        if (!_connections.TryGetValue(callId, out var connection) ||
            connection.Socket.State != WebSocketState.Open)
        {
            return false;
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(message);

        try
        {
            await connection.SendGate.WaitAsync(cancellationToken);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        try
        {
            if (connection.Socket.State != WebSocketState.Open)
            {
                _connections.TryRemove(callId, out _);
                return false;
            }

            await connection.Socket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken);
            return true;
        }
        catch (WebSocketException)
        {
            _connections.TryRemove(callId, out _);
            return false;
        }
        catch (ObjectDisposedException)
        {
            _connections.TryRemove(callId, out _);
            return false;
        }
        finally
        {
            try
            {
                connection.SendGate.Release();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private sealed record SimulatedLine(Func<string, Task> OnDigits, Func<Task> OnEnd);

    private sealed class RelayConnection(WebSocket socket) : IDisposable
    {
        public WebSocket Socket { get; } = socket;
        public SemaphoreSlim SendGate { get; } = new(1, 1);
        public void Dispose() => SendGate.Dispose();
    }
}

public static class ConversationRelayMessageParser
{
    public static Guid? GetCallId(JsonElement root)
    {
        if (!root.TryGetProperty("customParameters", out var parameters) ||
            !parameters.TryGetProperty("callId", out var callId))
        {
            return null;
        }

        return Guid.TryParse(callId.GetString(), out var parsed) ? parsed : null;
    }

    public static string? GetVoicePrompt(JsonElement root) =>
        root.TryGetProperty("voicePrompt", out var prompt) ? prompt.GetString() : null;

    public static bool IsFinal(JsonElement root) =>
        !root.TryGetProperty("last", out var last) || last.GetBoolean();

    public static string? GetHeardUntilInterrupt(JsonElement root) =>
        root.TryGetProperty("utteranceUntilInterrupt", out var heard) && heard.ValueKind == JsonValueKind.String
            ? heard.GetString()
            : null;

    public static string? GetDigit(JsonElement root) =>
        root.TryGetProperty("digit", out var digit) ? digit.GetString() : null;
}
