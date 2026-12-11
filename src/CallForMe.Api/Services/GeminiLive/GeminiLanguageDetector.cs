using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// Tells which language the other side speaks from a few seconds of their voice. A Live session tuned to Polish hears
/// Ukrainian (and its own transcript writes it) as Polish, so the session cannot notice by itself: a plain Gemini
/// request on the raw audio can.
/// </summary>
/// <summary>The language heard, and whether the model was sure (a short phrase or noise is not).</summary>
public sealed record LanguageGuess(string Code, bool Sure);

public static class GeminiLanguageDetector
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    /// <param name="pcm">16-bit little-endian mono PCM at the rate the call's audio goes to Gemini (<see cref="GeminiLiveOptions.InputSampleRate"/>).</param>
    /// <returns>A code from <see cref="CallLanguages.Supported"/>, or null when unsure or on any error.</returns>
    public static async Task<LanguageGuess?> DetectAsync(byte[] pcm, GeminiLiveOptions options, CancellationToken cancellationToken)
    {
        if (!options.IsConfigured || pcm.Length == 0)
        {
            return null;
        }

        var model = string.IsNullOrWhiteSpace(options.DetectModel) ? GeminiLiveOptions.DefaultDetectModel : options.DetectModel.Trim();
        var body = new JsonObject
        {
            ["contents"] = new JsonArray(new JsonObject
            {
                ["parts"] = new JsonArray(
                    new JsonObject
                    {
                        ["text"] = "This is a person on a phone line (there may be noise or music). First line: the language they speak, one of " +
                                   string.Join(", ", CallLanguages.Supported) + ", or unknown, then a space and how sure you are, 0 to 100. " +
                                   "Second line: their words exactly as spoken, in that language's own alphabet (Ukrainian and Russian in Cyrillic). " +
                                   "Polish, Ukrainian, Russian and Czech are different languages. Music, noise or no clear words: write unknown 0 and nothing else."
                    },
                    new JsonObject
                    {
                        ["inlineData"] = new JsonObject { ["mimeType"] = "audio/wav", ["data"] = Convert.ToBase64String(Wav(pcm, options.InputSampleRate == GeminiLiveProtocol.PhoneSampleRate ? GeminiLiveProtocol.PhoneSampleRate : GeminiLiveProtocol.InputSampleRate)) }
                    })
            }),
            ["generationConfig"] = new JsonObject { ["temperature"] = 0, ["maxOutputTokens"] = 1024 }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("x-goog-api-key", options.ApiKey);
        using var response = await Http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        // A thinking model may spend the whole budget on thoughts and return no text: that is "unsure", not an error.
        var text = "";
        if (document.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0 &&
            candidates[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
        {
            text = string.Concat(parts.EnumerateArray()
                .Where(part => !(part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True))
                .Select(part => part.TryGetProperty("text", out var value) ? value.GetString() : ""));
        }

        return Parse(text);
    }

    internal static LanguageGuess? Parse(string? answer)
    {
        var lines = (answer ?? "").Trim().Split('\n', 2, StringSplitOptions.TrimEntries);
        var head = lines[0];
        var words = lines.Length > 1 ? lines[1] : "";
        var code = CallLanguages.Supported.FirstOrDefault(item => head.Contains(item, StringComparison.OrdinalIgnoreCase));
        if (code is null || !Matches(code, words))
        {
            // Noise and music came back as Russian or Ukrainian: a guess counts only with words that fit it.
            return null;
        }

        var digits = System.Text.RegularExpressions.Regex.Match(head.Replace(code, "", StringComparison.OrdinalIgnoreCase), @"\d+");
        return new LanguageGuess(code, digits.Success && int.TryParse(digits.Value, out var certainty) && certainty >= SureAt);
    }

    /// <summary>The written words are real speech in that language: at least three words, in its alphabet.</summary>
    internal static bool Matches(string code, string words)
    {
        var letters = words.Where(char.IsLetter).ToArray();
        if (words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 3 || letters.Length < 8)
        {
            return false;
        }

        var cyrillic = letters.Count(ch => ch is >= '\u0400' and <= '\u04FF') > letters.Length * 0.8;
        var lower = words.ToLowerInvariant();
        return code switch
        {
            "uk-UA" => cyrillic && lower.IndexOfAny(['і', 'ї', 'є', 'ґ']) >= 0,
            "ru-RU" => cyrillic && lower.IndexOfAny(['і', 'ї', 'є', 'ґ']) < 0,
            _ => !cyrillic && letters.Count(ch => ch < '\u0250') > letters.Length * 0.8
        };
    }

    /// <summary>Below this the guess only counts when the next phrase agrees.</summary>
    public const int SureAt = 90;

    private static byte[] Wav(byte[] pcm, int sampleRate)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + pcm.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(pcm.Length);
        writer.Write(pcm);
        writer.Flush();
        return stream.ToArray();
    }
}
