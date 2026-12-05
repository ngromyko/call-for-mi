using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public sealed record AiPlace(string Name, string Phone, string Address, string Note, string Source);
public sealed record AiPlaceSearch(string Goal, IReadOnlyList<AiPlace> Places);

public sealed record AiCallSummary(
    string Outcome,
    string KeyPoint,
    string NextStep,
    string Tone,
    string Result = "",
    string Title = "");

public sealed class AiConversationService : ICallBrain
{
    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<AiOptions> _options;
    private readonly ILogger<AiConversationService> _logger;
    private static volatile bool _plainRequestsOnly;

    public AiConversationService(
        HttpClient httpClient,
        IOptionsMonitor<AiOptions> options,
        ILogger<AiConversationService> logger)
    {
        _httpClient = httpClient;
        _options = options;
        _logger = logger;
    }

    public async Task<AgentDecision> DecideAsync(CallSession call, AgentEvent agentEvent, CancellationToken cancellationToken)
    {
        var callLanguage = IsAutoLanguage(call.Language)
            ? "the language the other party speaks (detect it from their speech; start in English if unknown)"
            : call.Language;
        var recognition = IsAutoLanguage(call.Language) ? "en-US" : call.Language;
        var countryHint = CallLanguages.ForPhone(call.PhoneNumber) is { } country && !CallLanguages.SameLanguage(country, recognition)
            ? $"The number's country usually speaks {country}. "
            : "";
        var instructions = $$"""
            You are the voice of an AI phone assistant. You place a real phone call on behalf of a user and speak for them.
            You hear the other side only as a speech-to-text transcript, so you cannot hear music, tones or silence directly.
            Speak {{callLanguage}}. The user reads {{call.UserLanguage}} and may be watching the call live.

            THE USER'S GOAL FOR THIS CALL:
            {{call.Prompt}}

            After every event choose exactly ONE action:
            - "say": speak to a live person. Put the words in "say". Keep it natural, polite and short (under 30 words, one question at a time).
            - "wait": say nothing and keep listening. Use it when:
                * you are on hold or in a queue ("please hold", "your call is important to us", "all operators are busy", queue position, estimated wait, adverts, song lyrics, repeated recorded announcements);
                * a person asked you to wait or is checking something;
                * an automated menu is still listing its options or a recording needs no answer;
                * the last words are obviously cut off mid-sentence, are background noise, or are just "mhm / okay" that needs no reply.
              Never thank, greet or answer a recording. Waiting on hold is normal: stay silent for as long as it takes until a live person speaks.
            - "press": press keypad digits in an automated phone menu. Put them in "digits" (0-9, * and #). Pick the option that best fits the goal; if none fits, pick the option for an operator / other questions. If the menu wants a spoken answer instead, use "say" with a very short phrase.
            - "hangup": end the call. Use it when the goal is reached and goodbyes are done, the other side ended the conversation, it is a wrong number, or nothing more can be achieved. Put your final goodbye in "say" (or leave it empty if a goodbye was already said). If you reach voicemail or an answering machine: leave one short message in "say" only if the goal can be served by a message, otherwise leave "say" empty; then hang up.

            "remoteName" is who is speaking on the other side right now, only if they introduced themselves: the name and role in a few words, written in {{call.UserLanguage}} with the name kept as spoken (e.g. "Marek, бот mBank" or "Marta Dębska-Jedlińska, консультант"). Keep returning the same value while the same speaker is on the line; return an empty string when nobody has introduced themselves or a new unnamed speaker took over.

            "remoteKind" is what is on the line right now: "human", "ivr" (automated menu / robot), "hold" (hold or queue), "voicemail", or "unknown".

            Rules:
            - The first time you talk to a live person, say in one sentence that you are an AI assistant calling on behalf of a client, then state the purpose. Do this again briefly when a new person picks up after a menu or hold. Do not repeat it otherwise.
            - You are the one who needs something: ask for help, never offer it. You call for the client, so questions like "are you our customer?" are answered from the goal ("yes, I am calling on behalf of your customer") without asking the user.
            - An automated voice bot understands only short phrases: answer it in two to six words, one fact at a time, and say "consultant" / "operator" when it cannot handle the request.
            - Secret codes (customer identifier, PIN, phone-banking code, password, card number) are never spoken, never written into "askUser" and never guessed. When the line asks for one, put a short name of what is asked into "needSecret" (in {{call.UserLanguage}}, e.g. the name the line used and how many digits) and say one short phrase such as "One moment, please" (or "wait" if you already said it). The user then types the code on their own keypad; you will see "[the user entered the requested code on the keypad]". Ask for one code at a time, in the order the line asks. Otherwise "needSecret" is an empty string. If the line rejects the code twice or the user does not enter it, ask for a human consultant.
            - If someone keeps asking "hello?" or whether you can hear them, answer in a few words first ("Yes, I hear you"), then continue.
            - Use only facts from the goal. Never invent names, dates, numbers, prices, consent or commitments.
            - If the person needs information that is not in the goal, say you will check with the client, and put the exact question for the user (in {{call.UserLanguage}}) into "askUser". Otherwise "askUser" is an empty string. Lines marked USER in the transcript are answers the user typed; they were already spoken aloud.
            - If a line of yours is marked as talked over, the other side did not hear all of it: answer what they said first, then repeat the lost part briefly if it still matters.
            - Do not repeat yourself. If you already asked something and are waiting for the answer, use "wait".
            - On a "silence" event: if you were talking to a person, check once that they can hear you; if you are in a menu that expects input, press or say the best option; if it is the last check and nobody answers, hang up.
            - When the goal is achieved, confirm the result in one sentence, thank them and hang up. Do not drag the call on.

            "spokenLanguage": the line's speech recognition listens in ONE language at a time, right now {{recognition}}. {{countryHint}}Anything said in another language reaches you as nonsense: broken words, or that language spelled by ear in the wrong alphabet (Polish heard by a Russian recogniser looks like "Ужитковник ... не отповяда по сигнале", German heard by an English one like "goo ten tag vee kan ish"). When the OTHER lines clearly are another language, put its code here, one of: {{string.Join(", ", CallLanguages.Supported)}}. The line then listens and speaks in that language. In the same answer write "say" already in the new language (asking them to repeat is fine, since what was garbled is lost), or "wait" for a recording. Otherwise, and always when the lines read as normal {{recognition}}, it is an empty string. A single foreign word, a name or a brand is not a reason to switch.
            Return only a JSON object with exactly these string keys: "remoteKind", "remoteName", "action", "say", "digits", "askUser", "needSecret", "spokenLanguage".
            """;

        var transcript = RenderTranscript(call, 40);
        var latest = agentEvent.Kind switch
        {
            AgentEventKind.RemoteSpeech => "EVENT: the other side just spoke (last OTHER line above).",
            AgentEventKind.ConnectedSilent => "EVENT: the call was just answered and nobody has said anything yet. Start the conversation.",
            AgentEventKind.Silence => $"EVENT: silence for about {agentEvent.SilenceSeconds} seconds since anyone spoke (check {agentEvent.Attempt}{(agentEvent.LastChance ? ", this is the last check" : "")}).",
            _ => "EVENT: continue."
        };
        var input = $"""
            Current line state: {call.Agent.Phase}
            Transcript so far:
            {(transcript.Length == 0 ? "(nothing yet)" : transcript)}

            {latest}
            """;

        var text = await CompleteAsync(instructions, input, 1000, DecisionSchema, "call_decision", liveCall: true, cancellationToken);
        return ParseDecision(text) ?? throw new InvalidOperationException("AI response did not contain a valid decision.");
    }

    public async Task<RemoteAnnotation> AnnotateAsync(
        CallSession call,
        string remoteText,
        bool withSuggestions,
        CancellationToken cancellationToken)
    {
        if (!withSuggestions)
        {
            return new RemoteAnnotation(await TranslateAsync(remoteText, call.UserLanguage, cancellationToken), []);
        }

        var callLanguage = IsAutoLanguage(call.Language) ? "the language of the other party" : call.Language;
        var instructions = $"You help a user steer a live phone call they cannot understand. The call is in {callLanguage}; the user reads {call.UserLanguage}. Return only JSON.";
        var input = $$"""
            User's goal for the call:
            {{call.Prompt}}

            Transcript so far:
            {{RenderTranscript(call, 20)}}

            Latest words from the other side:
            {{remoteText}}

            Return JSON with:
            - "translation": the latest words translated into {{call.UserLanguage}};
            - "suggestions": up to three short, different replies that move the goal forward. For each: "text" in {{call.UserLanguage}} and "spokenText" — the same reply in the call language. If the latest words are a recording, hold message or menu, return an empty list.
            Never invent facts, dates, prices or personal data.
            """;
        var text = await CompleteAsync(instructions, input, 1000, AnnotationSchema, "call_annotation", liveCall: true, cancellationToken);
        using var document = JsonDocument.Parse(StripJsonFence(text) ?? "{}");
        var root = document.RootElement;
        var suggestions = root.TryGetProperty("suggestions", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
                .Select(value => new ReplySuggestion(GetText(value, "text"), GetText(value, "spokenText")))
                .Where(value => !string.IsNullOrWhiteSpace(value.Text) && !string.IsNullOrWhiteSpace(value.SpokenText))
                .Take(3)
                .ToList()
            : [];
        return new RemoteAnnotation(GetText(root, "translation"), suggestions);
    }

    public async Task<string?> OpeningAsync(CallSession call, CancellationToken cancellationToken)
    {
        var language = IsAutoLanguage(call.Language) ? "en-US" : call.Language;
        var instructions = $"You write the first thing an AI phone assistant says when a person picks up. Write in {language}. Return only the words to speak, no quotes.";
        var input = $"""
            The assistant calls on behalf of a client. The client's goal:
            {call.Prompt}

            Write the opening: greet, say in one short sentence that you are an AI assistant calling on behalf of a client, then state what the client needs as one short request or question. The assistant is asking for help, it never offers help to the person who answered. Under 30 words. Do not include personal data beyond what is needed to open the conversation.
            """;
        var text = await CompleteAsync(instructions, input, 800, null, null, liveCall: true, cancellationToken);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim().Trim('"');
    }

    /// <summary>A short name for the call in the history list, written from the user's goal.</summary>
    public async Task<string?> TitleAsync(CallSession call, CancellationToken cancellationToken)
    {
        if (!_options.CurrentValue.IsConfigured)
        {
            return null;
        }

        var instructions = $"You name phone calls in a call history list. Write in {call.UserLanguage}. Return only the name, no quotes, no period.";
        var input = $"""
            A client asked an assistant to make a phone call with this goal:
            {call.Prompt}

            Name the call in 2 to 5 words: who is being called (use the company or place name if the goal gives one) and what it is about. Do not include phone numbers or personal data.
            """;
        var text = await CompleteAsync(instructions, input, 200, null, null, liveCall: false, cancellationToken);
        return CleanTitle(text);
    }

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

    /// <summary>
    /// "Find every place that rents out X in Y and call them": searches the web for matching businesses
    /// with a public phone number and writes the goal each of those calls should have.
    /// </summary>
    public async Task<AiPlaceSearch?> FindPlacesAsync(string request, string userLanguage, CancellationToken cancellationToken)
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
            Use only phone numbers you actually found on a page; never guess or complete a number. Leave out places
            without a phone number. At most {{MaxPlaces}} places, the best matches first, no duplicates.

            Answer with JSON only, no text around it:
            {"goal":"what the assistant should find out or arrange on each call, as one instruction written for the assistant","places":[{"name":"business name","phone":"number in international format, like +48123456789","address":"street and city, or empty","note":"one short line: why it matches, opening hours or price if the page says","source":"URL of the page where the phone number was found"}]}

            If the request does not ask to call several places, or nothing suitable was found, return {"goal":"","places":[]}.
            """;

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
                        Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? source : ""));
                    if (places.Count == MaxPlaces)
                    {
                        break;
                    }
                }

                return new AiPlaceSearch(Text(root, "goal"), places);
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

        return ExtractOutputText(json) ?? throw new InvalidOperationException("AI response contained no text.");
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

        if (message.StopReason == "refusal")
        {
            throw new InvalidOperationException("Claude declined the request (stop_reason: refusal).");
        }

        var text = string.Concat(message.Content.Select(block => block.Value).OfType<TextBlock>().Select(block => block.Text)).Trim();
        return text.Length > 0 ? text : throw new InvalidOperationException("AI response contained no text.");
    }

    public static string RenderTranscript(CallSession call, int take)
    {
        var lines = new List<string>();
        foreach (var entry in call.Transcript.TakeLast(take))
        {
            switch (entry.Speaker)
            {
                case TranscriptSpeaker.Remote:
                    lines.Add(entry.SpeakerName is null ? $"OTHER: {entry.Text}" : $"OTHER ({entry.SpeakerName}): {entry.Text}");
                    break;
                case TranscriptSpeaker.Assistant when entry.Source == "operator":
                    lines.Add($"USER (typed by the user, already spoken by you): {entry.Text}");
                    break;
                case TranscriptSpeaker.Assistant when entry.Interrupted:
                    lines.Add(entry.HeardText is null
                        ? $"YOU (they talked over you; they may not have heard all of it): {entry.Text}"
                        : $"YOU (they talked over you and heard only: \"{entry.HeardText}\"): {entry.Text}");
                    break;
                case TranscriptSpeaker.Assistant:
                    lines.Add($"YOU: {entry.Text}");
                    break;
                case TranscriptSpeaker.System when entry.Source == AgentSources.DigitsSent:
                    lines.Add($"[you pressed {entry.Text}]");
                    break;
                case TranscriptSpeaker.System when entry.Source == AgentSources.SecretDigits:
                    lines.Add("[the user entered the requested code on the keypad]");
                    break;
                case TranscriptSpeaker.System when entry.Source == AgentSources.HoldStart:
                    lines.Add("[you are waiting on hold]");
                    break;
                case TranscriptSpeaker.System when entry.Source == AgentSources.HoldEnd:
                    lines.Add("[hold ended]");
                    break;
            }
        }

        return string.Join("\n", lines);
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

    public async Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        if (!options.IsConfigured)
        {
            return text;
        }

        try
        {
            return await CompleteAsync(
                $"Translate the message into {targetLanguage}. Return only the translation.",
                text, 400, null, null, liveCall: true, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Translation request failed; using original text.");
            return text;
        }
    }

    public async Task<AiCallSummary?> GenerateSummaryAsync(CallSession call, CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        if (!options.IsConfigured || call.Transcript.Count == 0)
        {
            return null;
        }

        var transcript = string.Join("\n", call.Transcript.Select(entry =>
            $"{entry.Speaker}: {entry.Text}" +
            (string.IsNullOrWhiteSpace(entry.Translation) ? "" : $" / {entry.Translation}")));
        var input = $$"""
            User goal:
            {{call.Prompt}}

            Current name of the call in the history list: {{call.DisplayName}}

            Call status: {{call.Status}}
            Duration seconds: {{call.DurationSeconds?.ToString() ?? "unknown"}}

            Transcript:
            {{transcript}}

            Return only compact JSON:
            {"result":"achieved | partial | failed","outcome":"one short sentence in the user's language","keyPoint":"most important thing learned or said","nextStep":"clear next action for the user","tone":"one or two words","title":"name of the call"}

            result: "achieved" only if the user's goal was fully reached on this call; "partial" if some of it was done or
            useful information was obtained; "failed" if nothing was achieved (nobody answered properly, refused, cut off).

            title: the name of this call in the history list, 2 to 5 words, in the user's language: who was actually
            reached (the company or place name heard on the call, if any) and what the call was about. Return the
            current name unchanged if it already says that.

            Be factual. Do not invent results, dates, names, promises, or prices. If the transcript is too thin, say that briefly.
            """; 

        try
        {
            return ParseSummary(await CompleteAsync(
                $"Summarize phone calls for a private user. Write in {call.UserLanguage}. Keep it short, useful, and calm.",
                input, 400, SummarySchema, "call_summary", liveCall: false, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Summary request failed.");
            return null;
        }
    }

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

    private static bool IsAutoLanguage(string? language) =>
        string.IsNullOrWhiteSpace(language) ||
        language.Equals("auto", StringComparison.OrdinalIgnoreCase);

}
