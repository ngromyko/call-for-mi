using System.Collections.Concurrent;
using System.Net.WebSockets;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>The Gemini Live bridges of calls that are on the line right now, so user actions can reach them.</summary>
public sealed class GeminiBridgeRegistry
{
    private readonly ConcurrentDictionary<Guid, GeminiCallBridge> _bridges = new();

    /// <summary>Calls on the line right now.</summary>
    public int Count => _bridges.Count;

    public void Register(GeminiCallBridge bridge) => _bridges[bridge.CallId] = bridge;

    public void Unregister(GeminiCallBridge bridge) =>
        _bridges.TryRemove(new KeyValuePair<Guid, GeminiCallBridge>(bridge.CallId, bridge));

    public bool TryGet(Guid callId, out GeminiCallBridge bridge)
    {
        if (_bridges.TryGetValue(callId, out var found) && found.IsOpen)
        {
            bridge = found;
            return true;
        }

        bridge = null!;
        return false;
    }
}

/// <summary>Twilio's media WebSocket as the bridge's phone side; sends are serialised, as WebSocket requires.</summary>
public sealed class WebSocketMediaSink(WebSocket socket) : IMediaStreamSink
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task SendAsync(byte[] message, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                await socket.SendAsync(message, WebSocketMessageType.Text, true, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
