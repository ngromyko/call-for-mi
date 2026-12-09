using System.Globalization;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

/// <summary>One item of what a call cost us.</summary>
public sealed record CallCostItem(string Component, decimal Amount, string Source, long InputTokens, long CachedTokens, long OutputTokens, string? Detail);

public static class CostComponents
{
    /// <summary>The phone line itself, as Twilio bills it.</summary>
    public const string TwilioVoice = "twilio_voice";
    /// <summary>Twilio ConversationRelay (speech recognition and synthesis), billed per minute.</summary>
    public const string TwilioRelay = "twilio_relay";
    /// <summary>The Gemini Live session that talks on the call.</summary>
    public const string Gemini = "gemini";
    /// <summary>The text model (OpenAI or Claude): decisions, translation, title, summary, answer options.</summary>
    public const string TextAi = "text_ai";
}

public static class CostSources
{
    /// <summary>The provider's own figure for this call.</summary>
    public const string Actual = "actual";
    /// <summary>Tokens the provider reported for this call, at the price list.</summary>
    public const string Tokens = "tokens";
    /// <summary>
    /// The provider's own price list for this exact route (Twilio Pricing API: from our number to theirs) times the
    /// started minutes Twilio reported. Used when Twilio leaves the call's price empty.
    /// </summary>
    public const string PriceList = "price_list";
    /// <summary>A rate times the billed minutes: what the provider will charge, not a figure it gave us.</summary>
    public const string Tariff = "tariff";
}

/// <summary>Keeps what each call cost us, item by item, and how each figure was obtained.</summary>
public sealed class CallCostLedger(SqliteDatabase database, IOptionsMonitor<CostOptions> prices)
{
    public CostOptions Prices => prices.CurrentValue;

    /// <summary>Adds tokens of the text model to a call: every request of the call is added up.</summary>
    public Task AddTextAiAsync(Guid callId, long input, long cached, long output, string model, CancellationToken cancellationToken) =>
        AddTextAiAsync(callId.ToString(), input, cached, output, model, cancellationToken);

    /// <summary>
    /// AI work that belongs to no call (finding places to call, the Telegram bot) is kept per day under
    /// "other:YYYY-MM-DD", so the total spend is complete.
    /// </summary>
    public static string OtherKey(DateTimeOffset when) => "other:" + when.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task AddTextAiAsync(string key, long input, long cached, long output, string model, CancellationToken cancellationToken)
    {
        var price = prices.CurrentValue.PriceFor(model);
        var amount = ((input - cached) * price.Input + cached * price.CachedInput + output * price.Output) / 1_000_000m;
        if (!price.Known)
        {
            model += " (no price for this model: fallback prices)";
        }
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO call_costs (call_id, component, amount, source, input_tokens, cached_tokens, output_tokens, detail, updated_at)
            VALUES ($call, $component, $amount, $source, $input, $cached, $output, $detail, $now)
            ON CONFLICT(call_id, component) DO UPDATE SET
                amount = amount + excluded.amount,
                input_tokens = input_tokens + excluded.input_tokens,
                cached_tokens = cached_tokens + excluded.cached_tokens,
                output_tokens = output_tokens + excluded.output_tokens,
                detail = excluded.detail,
                updated_at = excluded.updated_at
            """;
        command.Parameters.AddWithValue("$call", key);
        command.Parameters.AddWithValue("$component", CostComponents.TextAi);
        command.Parameters.AddWithValue("$amount", (double)amount);
        command.Parameters.AddWithValue("$source", CostSources.Tokens);
        command.Parameters.AddWithValue("$input", input);
        command.Parameters.AddWithValue("$cached", cached);
        command.Parameters.AddWithValue("$output", output);
        command.Parameters.AddWithValue("$detail", model);
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Writes one item of a call's cost, replacing what was there for it.</summary>
    public async Task SetAsync(Guid callId, string component, decimal amount, string source, string? detail, CancellationToken cancellationToken,
        long input = 0, long cached = 0, long output = 0)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO call_costs (call_id, component, amount, source, input_tokens, cached_tokens, output_tokens, detail, updated_at)
            VALUES ($call, $component, $amount, $source, $input, $cached, $output, $detail, $now)
            ON CONFLICT(call_id, component) DO UPDATE SET
                amount = excluded.amount, source = excluded.source, input_tokens = excluded.input_tokens,
                cached_tokens = excluded.cached_tokens, output_tokens = excluded.output_tokens,
                detail = excluded.detail, updated_at = excluded.updated_at
            """;
        command.Parameters.AddWithValue("$call", callId.ToString());
        command.Parameters.AddWithValue("$component", component);
        command.Parameters.AddWithValue("$amount", (double)amount);
        command.Parameters.AddWithValue("$source", source);
        command.Parameters.AddWithValue("$input", input);
        command.Parameters.AddWithValue("$cached", cached);
        command.Parameters.AddWithValue("$output", output);
        command.Parameters.AddWithValue("$detail", (object?)detail ?? DBNull.Value);
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>The Gemini Live session of a call, from the tokens Gemini reported, split by audio and text.</summary>
    public Task SetGeminiAsync(Guid callId, GeminiTokenUsage usage, string model, CancellationToken cancellationToken)
    {
        var price = prices.CurrentValue;
        var amount = (usage.AudioInput * price.GeminiAudioInputPer1M
            + usage.TextInput * price.GeminiTextInputPer1M
            + usage.AudioOutput * price.GeminiAudioOutputPer1M
            + usage.TextOutput * price.GeminiTextOutputPer1M) / 1_000_000m;
        var detail = string.Create(CultureInfo.InvariantCulture,
            $"{model}; audio in {usage.AudioInput}, text in {usage.TextInput}, audio out {usage.AudioOutput}, text out {usage.TextOutput}");
        return SetAsync(callId, CostComponents.Gemini, amount, CostSources.Tokens, detail, cancellationToken,
            usage.AudioInput + usage.TextInput, 0, usage.AudioOutput + usage.TextOutput);
    }

    public async Task<IReadOnlyDictionary<string, List<CallCostItem>>> ForCallsAsync(IReadOnlyCollection<string> callIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, List<CallCostItem>>(StringComparer.OrdinalIgnoreCase);
        if (callIds.Count == 0)
        {
            return result;
        }

        await using var connection = database.OpenConnection();
        foreach (var chunk in callIds.Chunk(400))
        {
            await using var command = connection.CreateCommand();
            var names = chunk.Select((_, index) => $"$c{index}").ToArray();
            command.CommandText = $"""
                SELECT call_id, component, amount, source, input_tokens, cached_tokens, output_tokens, detail
                FROM call_costs WHERE call_id IN ({string.Join(",", names)})
                """;
            for (var index = 0; index < chunk.Length; index++)
            {
                command.Parameters.AddWithValue(names[index], chunk[index]);
            }

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetString(0);
                if (!result.TryGetValue(id, out var list))
                {
                    result[id] = list = [];
                }

                list.Add(new CallCostItem(
                    reader.GetString(1),
                    Math.Round((decimal)reader.GetDouble(2), 6),
                    reader.GetString(3),
                    reader.GetInt64(4),
                    reader.GetInt64(5),
                    reader.GetInt64(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7)));
            }
        }

        return result;
    }
}

/// <summary>Tokens of one Gemini Live session, by modality (thinking counts as text output).</summary>
public sealed class GeminiTokenUsage
{
    public long AudioInput { get; set; }
    public long TextInput { get; set; }
    public long AudioOutput { get; set; }
    public long TextOutput { get; set; }

    public bool IsEmpty => AudioInput + TextInput + AudioOutput + TextOutput == 0;
}
