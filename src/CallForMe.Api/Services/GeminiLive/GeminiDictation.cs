using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>Speech to text for the goal field: the user dictates, Gemini writes it down in the language spoken.</summary>
public static class GeminiDictation
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <param name="wav">A WAV recording from the browser (up to about a minute).</param>
    /// <returns>The words as text, or "" when nothing clear was said.</returns>
    public static async Task<string> TranscribeAsync(byte[] wav, GeminiLiveOptions options, CancellationToken cancellationToken)
    {
        var model = string.IsNullOrWhiteSpace(options.DetectModel) ? GeminiLiveOptions.DefaultDetectModel : options.DetectModel.Trim();
        var body = new JsonObject
        {
            ["contents"] = new JsonArray(new JsonObject
            {
                ["parts"] = new JsonArray(
                    new JsonObject
                    {
                        ["text"] = "Write down what this person says, in the language they speak, with normal punctuation. " +
                                   "It is a task for a phone assistant, such as whom to call and what to ask. Return only their words; " +
                                   "no quotes, no comments. If nothing clear is said, return nothing."
                    },
                    new JsonObject
                    {
                        ["inlineData"] = new JsonObject { ["mimeType"] = "audio/wav", ["data"] = Convert.ToBase64String(wav) }
                    })
            }),
            ["generationConfig"] = new JsonObject { ["temperature"] = 0, ["maxOutputTokens"] = 2048 }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("x-goog-api-key", options.ApiKey);
        using var response = await Http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (!document.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0 ||
            !candidates[0].TryGetProperty("content", out var content) || !content.TryGetProperty("parts", out var parts))
        {
            return "";
        }

        return string.Concat(parts.EnumerateArray()
            .Where(part => !(part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True))
            .Select(part => part.TryGetProperty("text", out var value) ? value.GetString() : "")).Trim();
    }
}
