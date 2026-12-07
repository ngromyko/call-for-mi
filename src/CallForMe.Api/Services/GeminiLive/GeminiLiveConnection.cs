using System.Net.WebSockets;
using System.Text;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>One Gemini Live WebSocket session. An interface so the bridge can be tested without the network.</summary>
public interface IGeminiLiveConnection : IAsyncDisposable
{
    Task SendAsync(string json, CancellationToken cancellationToken);
    /// <summary>The next server message, or null once the server closed the session.</summary>
    Task<GeminiServerMessage?> ReceiveAsync(CancellationToken cancellationToken);
}

public interface IGeminiLiveConnector
{
    /// <summary>Opens a session and sends <paramref name="setup"/>; the caller waits for setupComplete.</summary>
    Task<IGeminiLiveConnection> ConnectAsync(GeminiSessionSetup setup, CancellationToken cancellationToken);
}

/// <summary>Thrown instead of the socket's own errors, whose text could carry the request URL and with it the key.</summary>
public sealed class GeminiLiveException(string message) : Exception(message);

public sealed class GeminiLiveConnector(Microsoft.Extensions.Options.IOptionsMonitor<GeminiLiveOptions> options) : IGeminiLiveConnector
{
    public async Task<IGeminiLiveConnection> ConnectAsync(GeminiSessionSetup setup, CancellationToken cancellationToken)
    {
        var current = options.CurrentValue;
        if (!current.IsConfigured)
        {
            throw new GeminiLiveException("Gemini API key is not set.");
        }

        var endpoint = string.IsNullOrWhiteSpace(current.Endpoint) ? GeminiLiveOptions.DefaultEndpoint : current.Endpoint.Trim();
        var socket = new ClientWebSocket();
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        try
        {
            // The documented way to pass the key on this endpoint is the "key" query parameter. The URL is never
            // logged, and socket errors are replaced below so it cannot leak through an exception message either.
            var uri = new Uri($"{endpoint}?key={Uri.EscapeDataString(current.ApiKey.Trim())}");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await socket.ConnectAsync(uri, timeout.Token);
            var connection = new GeminiLiveConnection(socket);
            await connection.SendAsync(GeminiLiveProtocol.Setup(setup), cancellationToken);
            return connection;
        }
        catch (Exception exception) when (exception is WebSocketException or HttpRequestException or UriFormatException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            socket.Dispose();
            throw new GeminiLiveException($"Could not open a Gemini Live session ({exception.GetType().Name}, socket status {socket.CloseStatus?.ToString() ?? "none"}).");
        }
    }
}

internal sealed class GeminiLiveConnection(ClientWebSocket socket) : IGeminiLiveConnection
{
    private readonly SemaphoreSlim _sendGate = new(1, 1);

    public async Task SendAsync(string json, CancellationToken cancellationToken)
    {
        await _sendGate.WaitAsync(cancellationToken);
        try
        {
            if (socket.State != WebSocketState.Open)
            {
                throw new GeminiLiveException($"Gemini Live session is {socket.State}.");
            }

            await socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, cancellationToken);
        }
        catch (WebSocketException exception)
        {
            throw new GeminiLiveException($"Gemini Live send failed ({exception.WebSocketErrorCode}).");
        }
        finally
        {
            _sendGate.Release();
        }
    }

    public async Task<GeminiServerMessage?> ReceiveAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            WebSocketReceiveResult result;
            try
            {
                result = await socket.ReceiveAsync(buffer, cancellationToken);
            }
            catch (WebSocketException exception)
            {
                throw new GeminiLiveException($"Gemini Live receive failed ({exception.WebSocketErrorCode}).");
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                if (!string.IsNullOrWhiteSpace(socket.CloseStatusDescription) && socket.CloseStatus != WebSocketCloseStatus.NormalClosure)
                {
                    // Gemini explains a refused setup (bad model id, bad field) in the close reason.
                    return new GeminiServerMessage { Error = $"{socket.CloseStatus}: {socket.CloseStatusDescription}" };
                }

                return null;
            }

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                // Text or binary frame alike: both carry UTF-8 JSON.
                return GeminiLiveProtocol.Parse(message.ToArray());
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "call ended", timeout.Token);
            }
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
        finally
        {
            socket.Dispose();
            _sendGate.Dispose();
        }
    }
}
