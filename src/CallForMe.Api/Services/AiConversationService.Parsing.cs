using System.Text.Json;
using CallForMe.Api.Models;

namespace CallForMe.Api.Services;

public sealed partial class AiConversationService
{
    private static string? CleanTitle(string? text)
    {
        var title = (text ?? "").Split((char)10, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
            ?.Trim('"', '«', '»', '“', '”', '.', ' ');
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        return title.Length > 60 ? title[..60].TrimEnd() : title;
    }

    internal static AgentDecision? ParseDecision(string? text)
    {
        text = StripJsonFence(text);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var action = GetText(root, "action").ToLowerInvariant() switch
        {
            "say" => AgentAction.Say,
            "wait" => AgentAction.Wait,
            "press" => AgentAction.Press,
            "hangup" => AgentAction.Hangup,
            _ => (AgentAction?)null
        };
        if (action is null)
        {
            return null;
        }

        var kind = GetText(root, "remoteKind").ToLowerInvariant() switch
        {
            "human" => RemoteKind.Human,
            "ivr" => RemoteKind.Ivr,
            "hold" => RemoteKind.Hold,
            "voicemail" => RemoteKind.Voicemail,
            _ => RemoteKind.Unknown
        };
        var say = GetText(root, "say").Trim();
        var digits = new string(GetText(root, "digits").Where(ch => char.IsAsciiDigit(ch) || ch is '*' or '#' or 'w').ToArray());
        if (action == AgentAction.Say && say.Length == 0)
        {
            action = AgentAction.Wait;
        }

        if (action == AgentAction.Press && digits.Length == 0)
        {
            action = AgentAction.Wait;
        }

        return new AgentDecision(action.Value, say, digits, kind, GetText(root, "askUser").Trim(), GetText(root, "needSecret").Trim(), GetText(root, "remoteName").Trim(), CallLanguages.Normalize(GetText(root, "spokenLanguage")) ?? "");
    }

    private static string GetText(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static readonly object DecisionSchema = new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "remoteKind", "remoteName", "action", "say", "digits", "askUser", "needSecret", "spokenLanguage" },
        properties = new
        {
            spokenLanguage = new { type = "string", @enum = CallLanguages.Supported.Prepend("").ToArray() },
            remoteKind = new { type = "string", @enum = new[] { "human", "ivr", "hold", "voicemail", "unknown" } },
            action = new { type = "string", @enum = new[] { "say", "wait", "press", "hangup" } },
            say = new { type = "string" },
            digits = new { type = "string" },
            askUser = new { type = "string" },
            needSecret = new { type = "string" },
            remoteName = new { type = "string" }
        }
    };

    private static readonly object AnswerOptionsSchema = new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "options" },
        properties = new
        {
            options = new { type = "array", items = new { type = "string" } }
        }
    };

    private static readonly object AnnotationSchema = new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "translation", "suggestions" },
        properties = new
        {
            translation = new { type = "string" },
            suggestions = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    additionalProperties = false,
                    required = new[] { "text", "spokenText" },
                    properties = new
                    {
                        text = new { type = "string" },
                        spokenText = new { type = "string" }
                    }
                }
            }
        }
    };

    private static readonly object SummarySchema = new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "result", "outcome", "keyPoint", "nextStep", "tone", "title" },
        properties = new
        {
            result = new { type = "string", @enum = new[] { "achieved", "partial", "failed" } },
            outcome = new { type = "string" },
            keyPoint = new { type = "string" },
            nextStep = new { type = "string" },
            tone = new { type = "string" },
            title = new { type = "string" }
        }
    };

    private static string? ExtractOutputText(string responseJson)
    {
        using var response = JsonDocument.Parse(responseJson);
        foreach (var output in response.RootElement.GetProperty("output").EnumerateArray())
        {
            if (!output.TryGetProperty("content", out var content))
            {
                continue;
            }

            foreach (var item in content.EnumerateArray())
            {
                if (item.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                {
                    return text.GetString()?.Trim();
                }
            }
        }

        return null;
    }

    private static AiCallSummary? ParseSummary(string? text)
    {
        text = StripJsonFence(text);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        using var summary = JsonDocument.Parse(text);
        var root = summary.RootElement;
        return new AiCallSummary(
            root.TryGetProperty("outcome", out var outcome) ? outcome.GetString() ?? "" : "",
            root.TryGetProperty("keyPoint", out var keyPoint) ? keyPoint.GetString() ?? "" : "",
            root.TryGetProperty("nextStep", out var nextStep) ? nextStep.GetString() ?? "" : "",
            root.TryGetProperty("tone", out var tone) ? tone.GetString() ?? "" : "",
            root.TryGetProperty("result", out var result) && result.GetString() is "achieved" or "partial" or "failed"
                ? result.GetString()!
                : "",
            root.TryGetProperty("title", out var title) ? CleanTitle(title.GetString()) ?? "" : "");
    }

    private static string? StripJsonFence(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            text = text.Trim('`').Trim();
            if (text.StartsWith("json", StringComparison.OrdinalIgnoreCase))
            {
                text = text[4..].Trim();
            }
        }

        return text;
    }
}
