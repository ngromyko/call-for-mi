using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

public sealed partial class AiConversationService
{
    private async Task<string> CompleteAsync(
        string instructions,
        string input,
        int maxOutputTokens,
        object? schema,
        string? schemaName,
        bool liveCall,
        CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        if (!options.IsConfigured)
        {
            throw new InvalidOperationException("AI is not configured. Set AI:Enabled and AI:ApiKey before handling real calls.");
        }

        if (options.IsAnthropic)
        {
            return await CompleteWithClaudeAsync(options, instructions, input, maxOutputTokens, schema, liveCall, cancellationToken);
        }

        var structured = schema is not null && !_plainRequestsOnly;
        var (status, json) = await SendAsync(structured);
        if (status == 400 && structured)
        {
            // The configured model or gateway rejected structured output / reasoning settings.
            // The prompts also ask for JSON in words, so fall back to a plain request from now on.
            _logger.LogWarning("AI rejected the structured request; falling back to plain requests. Response: {Body}", json);
            _plainRequestsOnly = true;
            (status, json) = await SendAsync(false);
        }

        if (status is < 200 or >= 300)
        {
            throw new InvalidOperationException($"AI request failed with status {status}: {json}");
        }

        async Task<(int Status, string Json)> SendAsync(bool rich)
        {
            var body = new Dictionary<string, object?>
            {
                ["model"] = options.Model,
                ["instructions"] = instructions,
                ["input"] = input,
                ["max_output_tokens"] = maxOutputTokens
            };
            if (rich && schema is not null)
            {
                body["text"] = new
                {
                    format = new { type = "json_schema", name = schemaName, strict = true, schema }
                };
            }

            if (rich && liveCall && !string.IsNullOrWhiteSpace(options.ReasoningEffort))
            {
                body["reasoning"] = new { effort = options.ReasoningEffort.Trim() };
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, $"{options.BaseUrl.TrimEnd('/')}/responses");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
        }

        await RecordOpenAiUsageAsync(json, options.Model);
        return ExtractOutputText(json) ?? throw new InvalidOperationException("AI response contained no text.");
    }

    // The Responses API reports input tokens (cached ones included) and output tokens (reasoning included).
    private Task RecordOpenAiUsageAsync(string json, string model)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
            {
                return Task.CompletedTask;
            }

            static long Read(JsonElement element, string name) =>
                element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;
            var cached = usage.TryGetProperty("input_tokens_details", out var details) ? Read(details, "cached_tokens") : 0;
            var reported = document.RootElement.TryGetProperty("model", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            return RecordUsageAsync(Read(usage, "input_tokens"), cached, Read(usage, "output_tokens"), string.IsNullOrWhiteSpace(reported) ? model : reported!);
        }
        catch (JsonException)
        {
            return Task.CompletedTask;
        }
    }

    private async Task<string> CompleteWithClaudeAsync(
        AiOptions options,
        string instructions,
        string input,
        int maxOutputTokens,
        object? schema,
        bool liveCall,
        CancellationToken cancellationToken)
    {
        // The call agent has its own failure handling, so one quick retry is enough here.
        // The endpoint is always explicit so a stray ANTHROPIC_BASE_URL on the host cannot redirect calls.
        var client = new AnthropicClient
        {
            ApiKey = options.ApiKey,
            HttpClient = _httpClient,
            MaxRetries = 1,
            BaseUrl = string.IsNullOrWhiteSpace(options.BaseUrl) ? "https://api.anthropic.com" : options.BaseUrl.Trim()
        };

        Effort? effort = options.ReasoningEffort.Trim().ToLowerInvariant() switch
        {
            "low" => Effort.Low,
            "medium" => Effort.Medium,
            "high" => Effort.High,
            _ => null
        };
        // On a live call every second of silence is heard by the other side: unless an effort is configured,
        // thinking is off and effort is low. Summaries and other offline work use the model's defaults.
        var fast = liveCall && effort is null;
        // Only the Haiku line lets thinking be switched off outright; other models just run at low effort.
        var noThinking = fast && options.Model.Contains("haiku", StringComparison.OrdinalIgnoreCase);

        async Task<Message> SendAsync(bool rich)
        {
            var parameters = new MessageCreateParams
            {
                Model = options.Model,
                // With thinking on, the thinking tokens count towards the cap too.
                MaxTokens = rich && noThinking ? maxOutputTokens : maxOutputTokens + 3000,
                System = instructions,
                Messages = [new UserMessageParam { Content = input }],
                Thinking = rich && noThinking ? new ThinkingConfigDisabled() : null,
                OutputConfig = !rich
                    ? null
                    : new OutputConfig
                    {
                        Effort = fast ? Effort.Low : effort,
                        Format = schema is null
                            ? null
                            : new JsonOutputFormat
                            {
                                Schema = JsonSerializer.SerializeToElement(schema)
                                    .EnumerateObject()
                                    .ToDictionary(property => property.Name, property => property.Value.Clone())
                            }
                    }
            };
            return await client.Messages.Create(parameters, cancellationToken: cancellationToken);
        }

        Message message;
        try
        {
            message = await SendAsync(!_plainRequestsOnly);
        }
        catch (AnthropicBadRequestException exception) when (!_plainRequestsOnly)
        {
            // The configured model rejected structured output or the thinking / effort settings.
            // The prompts also ask for JSON in words, so fall back to a plain request from now on.
            _logger.LogWarning(exception, "Claude rejected the structured request; falling back to plain requests.");
            _plainRequestsOnly = true;
            message = await SendAsync(false);
        }

        await RecordUsageAsync(
            message.Usage.InputTokens + (message.Usage.CacheReadInputTokens ?? 0) + (message.Usage.CacheCreationInputTokens ?? 0),
            message.Usage.CacheReadInputTokens ?? 0,
            message.Usage.OutputTokens,
            string.IsNullOrWhiteSpace(message.Model) ? options.Model : message.Model);

        if (message.StopReason == "refusal")
        {
            throw new InvalidOperationException("Claude declined the request (stop_reason: refusal).");
        }

        var text = string.Concat(message.Content.Select(block => block.Value).OfType<TextBlock>().Select(block => block.Text)).Trim();
        return text.Length > 0 ? text : throw new InvalidOperationException("AI response contained no text.");
    }
}
