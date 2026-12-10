using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services.GeminiLive;

public enum MediaStreamEventKind { Unknown, Connected, Start, Media, Mark, Dtmf, Stop }

/// <summary>One message from Twilio on a bidirectional Media Stream.</summary>
public sealed record MediaStreamEvent(
    MediaStreamEventKind Kind,
    string? StreamSid = null,
    string? CallSid = null,
    IReadOnlyDictionary<string, string>? Parameters = null,
    byte[]? Audio = null,
    string? MarkName = null,
    string? Digit = null);

/// <summary>
/// Twilio Media Streams wire format: JSON text frames, audio as base64 8 kHz μ-law. Kept apart from the bridge
/// so another carrier with its own framing (Telnyx, a SIP gateway) can be put behind the same bridge.
/// </summary>
public static class MediaStreamProtocol
{
    public const string CallIdParameter = "callId";
    public const string TokenParameter = "token";
    public const string Path = "/twilio/media-stream";

    public static MediaStreamEvent Parse(ReadOnlySpan<byte> json)
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        var name = Text(root, "event");
        var streamSid = Text(root, "streamSid");
        switch (name)
        {
            case "connected":
                return new MediaStreamEvent(MediaStreamEventKind.Connected);
            case "start":
            {
                var start = root.TryGetProperty("start", out var startElement) ? startElement : default;
                var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
                if (start.ValueKind == JsonValueKind.Object &&
                    start.TryGetProperty("customParameters", out var custom) &&
                    custom.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in custom.EnumerateObject())
                    {
                        if (property.Value.ValueKind == JsonValueKind.String)
                        {
                            parameters[property.Name] = property.Value.GetString() ?? "";
                        }
                    }
                }

                return new MediaStreamEvent(
                    MediaStreamEventKind.Start,
                    streamSid ?? (start.ValueKind == JsonValueKind.Object ? Text(start, "streamSid") : null),
                    start.ValueKind == JsonValueKind.Object ? Text(start, "callSid") : null,
                    parameters);
            }
            case "media":
            {
                if (!root.TryGetProperty("media", out var media) || media.ValueKind != JsonValueKind.Object)
                {
                    return new MediaStreamEvent(MediaStreamEventKind.Unknown, streamSid);
                }

                // Bidirectional streams only carry the caller's side, but stay safe if both tracks are ever sent.
                var track = Text(media, "track");
                if (track is not null && !track.StartsWith("inbound", StringComparison.OrdinalIgnoreCase))
                {
                    return new MediaStreamEvent(MediaStreamEventKind.Unknown, streamSid);
                }

                var payload = Text(media, "payload");
                return new MediaStreamEvent(
                    MediaStreamEventKind.Media,
                    streamSid,
                    Audio: string.IsNullOrEmpty(payload) ? [] : Convert.FromBase64String(payload));
            }
            case "mark":
                return new MediaStreamEvent(
                    MediaStreamEventKind.Mark,
                    streamSid,
                    MarkName: root.TryGetProperty("mark", out var mark) ? Text(mark, "name") : null);
            case "dtmf":
                return new MediaStreamEvent(
                    MediaStreamEventKind.Dtmf,
                    streamSid,
                    Digit: root.TryGetProperty("dtmf", out var dtmf) ? Text(dtmf, "digit") : null);
            case "stop":
                return new MediaStreamEvent(
                    MediaStreamEventKind.Stop,
                    streamSid,
                    root.TryGetProperty("stop", out var stop) ? Text(stop, "callSid") : null);
            default:
                return new MediaStreamEvent(MediaStreamEventKind.Unknown, streamSid);
        }
    }

    public static byte[] Media(string streamSid, ReadOnlySpan<byte> muLaw) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            @event = "media",
            streamSid,
            media = new { payload = Convert.ToBase64String(muLaw) }
        });

    /// <summary>Twilio echoes a mark back once every sound queued before it has been played.</summary>
    public static byte[] Mark(string streamSid, string name) =>
        JsonSerializer.SerializeToUtf8Bytes(new { @event = "mark", streamSid, mark = new { name } });

    /// <summary>Drops every sound still queued on Twilio's side: used when the other side talks over the assistant.</summary>
    public static byte[] Clear(string streamSid) =>
        JsonSerializer.SerializeToUtf8Bytes(new { @event = "clear", streamSid });

    /// <summary>
    /// Keypad digits played into the call by Twilio itself as real DTMF (0-9, *, #, "w" = half-second pause). Phone
    /// menus recognise these reliably, unlike tones mixed into our own audio. Played in order with media messages.
    /// </summary>
    public static byte[] Dtmf(string streamSid, string digits) =>
        JsonSerializer.SerializeToUtf8Bytes(new { @event = "dtmf", streamSid, dtmf = new { digits } });

    /// <summary>
    /// Proof that a stream was started by our own TwiML for this call: Twilio does not allow a query string on the
    /// stream URL, so the token travels as a custom parameter and is checked on the "start" message.
    /// </summary>
    public static string Token(Guid callId, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"media-stream:{callId:N}"));
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static bool IsValidToken(Guid callId, string? token, string secret) =>
        !string.IsNullOrEmpty(token) &&
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(token),
            Encoding.ASCII.GetBytes(Token(callId, secret)));

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

public static class MediaStreamTwiml
{
    /// <summary>&lt;Connect&gt;&lt;Stream&gt;: a two-way raw audio stream for the Gemini Live engine.</summary>
    public static string Create(CallSession call, TwilioOptions options)
    {
        var url = options.PublicBaseUrl.TrimEnd('/')
            .Replace("https://", "wss://", StringComparison.OrdinalIgnoreCase)
            .Replace("http://", "ws://", StringComparison.OrdinalIgnoreCase) + MediaStreamProtocol.Path;
        var stream = new XElement("Stream",
            new XAttribute("url", url),
            new XElement("Parameter",
                new XAttribute("name", MediaStreamProtocol.CallIdParameter),
                new XAttribute("value", call.Id)),
            new XElement("Parameter",
                new XAttribute("name", MediaStreamProtocol.TokenParameter),
                new XAttribute("value", MediaStreamProtocol.Token(call.Id, options.AuthToken))));
        var response = new XElement("Response", new XElement("Connect", stream));
        return new XDocument(new XDeclaration("1.0", "UTF-8", null), response).ToString();
    }
}
