using System.Text.Json;

namespace CallForMe.Api.Services;

/// <summary>What the Telegram bot should say and do in reply to one message.</summary>
public sealed record BotTurn(string? Reply, string Action, string? PhoneNumber, string? Goal, string? CallLanguage, string? Message);

public sealed partial class AiConversationService
{
    private static readonly object BotTurnSchema = new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "reply", "action", "phoneNumber", "goal", "callLanguage", "message" },
        properties = new
        {
            reply = new { type = "string" },
            action = new { type = "string", @enum = new[] { "none", "create_call", "answer_call", "end_call" } },
            phoneNumber = new { type = new[] { "string", "null" } },
            goal = new { type = new[] { "string", "null" } },
            callLanguage = new { type = new[] { "string", "null" } },
            message = new { type = new[] { "string", "null" } }
        }
    };

    public async Task<BotTurn?> BotTurnAsync(string instructions, string input, CancellationToken cancellationToken)
    {
        try
        {
            var text = StripJsonFence(await CompleteAsync(
                instructions + "\n\nReturn only JSON: {\"reply\":\"…\",\"action\":\"none|create_call|answer_call|end_call\",\"phoneNumber\":null,\"goal\":null,\"callLanguage\":null,\"message\":null}",
                input, 900, BotTurnSchema, "bot_turn", liveCall: false, cancellationToken));
            return ParseBotTurn(text);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Telegram bot AI request failed.");
            return null;
        }
    }

    public static BotTurn? ParseBotTurn(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        string? Read(string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } item
                ? item.Trim()
                : null;
        var action = Read("action") is "create_call" or "answer_call" or "end_call" ? Read("action")! : "none";
        return new BotTurn(Read("reply"), action, Read("phoneNumber"), Read("goal"), Read("callLanguage"), Read("message"));
    }
}
