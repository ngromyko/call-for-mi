using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

public sealed partial class AiConversationService
{
    /// <summary>
    /// "Find every place that rents out X in Y and call them": searches the web for matching businesses
    /// with a public phone number and writes the goal each of those calls should have.
    /// </summary>
    public async Task<AiPlaceSearch?> FindPlacesAsync(string request, string userLanguage, CancellationToken cancellationToken, IReadOnlyList<string>? skip = null)
    {
        var options = _options.CurrentValue;
        if (!options.IsConfigured)
        {
            return null;
        }

        var instructions = $"You prepare a round of phone calls for a private user. Search the web, then answer with JSON only. Write the goal, names and notes in {userLanguage}.";
        var input = $$"""
            The user's request:
            {{request}}

            Search the web for real businesses or organisations that match the request and have a public phone number.
            Read the request generously: it is spoken or typed quickly and may name a product, a brand or an online shop
            instead of a kind of place. Then find who can answer it by phone: shops and outlets that sell or stock it,
            the brand's or shop's own customer service line for that country, dealers, branches. If no city is named, use the
            country the request mentions, or search the whole country of the user's language.
            Use only phone numbers you actually found on a page; never guess or complete a number. Leave out places
            without a phone number. At most {{MaxPlaces}} places, the best matches first, no duplicates.

            Answer with JSON only, no text around it:
            {"goal":"what the assistant should find out or arrange on each call, as one instruction written for the assistant","hint":"","places":[{"name":"business name","phone":"number in international format, like +48123456789","address":"street and city, or empty","note":"one short line: why it matches, opening hours or price if the page says","source":"URL of the page where the phone number was found","website":"the business's own website, like https://example.com, or empty if you do not know it (not a directory, map or marketplace page)"}]}

            Return an empty list only when there is truly nobody with a phone number to ask. Then put in "hint" one short
            sentence for the user, in {{userLanguage}}, on what to add or change so a search can work (a city, a kind of shop,
            the exact product), for example: {"goal":"","hint":"...","places":[]}.
            """;
        if (skip is { Count: > 0 })
        {
            // "Find more": the user already has these; only new places (other names and other numbers) are wanted.
            input += "\n\nThe user already has these places. Do not return any of them again, nor any place with one of these phone numbers;"
                + " search further (other districts, other kinds of matching businesses, further result pages) for new ones:\n"
                + string.Join("\n", skip.Select(item => "- " + item));
        }

        var text = options.IsAnthropic
            ? await SearchWithClaudeAsync(options, instructions, input, cancellationToken)
            : await SearchWithOpenAiAsync(options, instructions, input, cancellationToken);
        return ParsePlaceSearch(text);
    }

    public const int MaxPlaces = 8;

    private async Task<string> SearchWithClaudeAsync(AiOptions options, string instructions, string input, CancellationToken cancellationToken)
    {
        var client = new AnthropicClient
        {
            ApiKey = options.ApiKey,
            HttpClient = _httpClient,
            MaxRetries = 1,
            BaseUrl = string.IsNullOrWhiteSpace(options.BaseUrl) ? "https://api.anthropic.com" : options.BaseUrl.Trim()
        };
        // The Haiku line takes the basic web search tool; larger models take the one that filters results itself.
        ToolUnion search = options.Model.Contains("haiku", StringComparison.OrdinalIgnoreCase)
            ? new ToolUnion(new WebSearchTool20250305 { MaxUses = 6 })
            : new ToolUnion(new WebSearchTool20260209 { MaxUses = 6 });
        var message = await client.Messages.Create(new MessageCreateParams
        {
            Model = options.Model,
            MaxTokens = 12000,
            System = instructions,
            Tools = [search],
            Messages = [new UserMessageParam { Content = input }]
        }, cancellationToken: cancellationToken);

        if (message.StopReason == "refusal")
        {
            throw new InvalidOperationException("Claude declined the request (stop_reason: refusal).");
        }

        // Search results and citations split the answer into several text blocks.
        return string.Concat(message.Content.Select(block => block.Value).OfType<TextBlock>().Select(block => block.Text));
    }

    private async Task<string> SearchWithOpenAiAsync(AiOptions options, string instructions, string input, CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = options.Model,
            ["instructions"] = instructions,
            ["input"] = input,
            ["max_output_tokens"] = 12000,
            ["tools"] = new object[] { new { type = "web_search" } }
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{options.BaseUrl.TrimEnd('/')}/responses");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"AI search request failed with status {(int)response.StatusCode}: {json}");
        }

        using var document = JsonDocument.Parse(json);
        var text = new StringBuilder();
        foreach (var output in document.RootElement.GetProperty("output").EnumerateArray())
        {
            if (!output.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var item in content.EnumerateArray())
            {
                if (item.TryGetProperty("text", out var part) && part.ValueKind == JsonValueKind.String)
                {
                    text.Append(part.GetString());
                }
            }
        }

        return text.ToString();
    }

    /// <summary>Reads the answer of a place search: the JSON object may sit inside other text.</summary>
    public static AiPlaceSearch? ParsePlaceSearch(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var end = text.LastIndexOf('}');
        for (var start = text.IndexOf('{'); start >= 0 && start < end; start = text.IndexOf('{', start + 1))
        {
            try
            {
                using var document = JsonDocument.Parse(text[start..(end + 1)]);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("places", out var list) || list.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var places = new List<AiPlace>();
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var phone = NormalizePhone(Text(item, "phone"));
                    var name = Text(item, "name");
                    if (phone is null || name.Length == 0 || places.Any(place => place.Phone == phone))
                    {
                        continue;
                    }

                    var source = Text(item, "source");
                    places.Add(new AiPlace(
                        name.Length > 80 ? name[..80] : name,
                        phone,
                        Text(item, "address"),
                        Text(item, "note"),
                        Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? source : "",
                        Uri.TryCreate(Text(item, "website"), UriKind.Absolute, out var site) && site.Scheme is "http" or "https" ? site.Host : ""));
                    if (places.Count == MaxPlaces)
                    {
                        break;
                    }
                }

                var hint = Text(root, "hint");
                return new AiPlaceSearch(Text(root, "goal"), places, hint.Length > 300 ? hint[..300] : hint);
            }
            catch (JsonException)
            {
                // Not the object we are looking for; try the next opening brace.
            }
        }

        return null;

        static string Text(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? (value.GetString() ?? "").Trim()
                : "";
    }

    /// <summary>"+48 12 345-67-89" becomes "+48123456789"; anything that is not a full international number is dropped.</summary>
    private static string? NormalizePhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (phone.TrimStart().StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (!phone.TrimStart().StartsWith('+'))
        {
            return null;
        }

        return digits.Length is >= 8 and <= 15 && digits[0] != '0' ? "+" + digits : null;
    }
}
