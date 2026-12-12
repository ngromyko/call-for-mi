using System.Text.Json;
using System.Text.Json.Nodes;

namespace CallForMe.Api.Services.GeminiLive;

public sealed record GeminiFunctionCall(string Id, string Name, IReadOnlyDictionary<string, string> Args)
{
    public string Arg(string name) => Args.TryGetValue(name, out var value) ? value.Trim() : "";
}

/// <summary>One message from the Gemini Live server, flattened to what the bridge acts on.</summary>
public sealed record GeminiServerMessage
{
    public bool SetupComplete { get; init; }
    public IReadOnlyList<byte[]> Audio { get; init; } = [];
    public bool Interrupted { get; init; }
    public bool TurnComplete { get; init; }
    public bool GenerationComplete { get; init; }
    public string? InputTranscription { get; init; }
    public string? OutputTranscription { get; init; }
    public IReadOnlyList<GeminiFunctionCall> FunctionCalls { get; init; } = [];
    public IReadOnlyList<string> CancelledCallIds { get; init; } = [];
    /// <summary>Set when the server is about to close the connection (for example "30s").</summary>
    public string? GoAwayTimeLeft { get; init; }
    public string? ResumptionHandle { get; init; }
    public int? PromptTokens { get; init; }
    public int? ResponseTokens { get; init; }
    /// <summary>The usage snapshot of the current turn, split by modality, when the message carries one.</summary>
    public GeminiTurnUsage? Usage { get; init; }
    public string? Error { get; init; }
    /// <summary>The server's own voice detection on the line (for example "ACTIVITY_START"), when it reports one.</summary>
    public string? VoiceActivity { get; init; }
    /// <summary>The model is not answering because it expects the other side to go on talking.</summary>
    public bool WaitingForInput { get; init; }
}

/// <summary>
/// One turn's usageMetadata. Gemini Live bills every turn on its whole context, so turns are added up.
/// Prompt tokens the modality breakdown leaves out are counted as text input; thinking is billed as text output.
/// </summary>
public sealed record GeminiTurnUsage(long AudioInput, long TextInput, long AudioOutput, long TextOutput);

/// <summary>Everything a Gemini Live session needs to start; the instruction and tools are built per call.</summary>
public sealed record GeminiSessionSetup(
    string Model,
    string SystemInstruction,
    string Voice,
    string? LanguageCode,
    IReadOnlyList<GeminiTool> Tools,
    string? ResumptionHandle = null,
    string? ThinkingLevel = null,
    bool GoogleSearch = false,
    int? SilenceDurationMs = null,
    bool LowStartSensitivity = false,
    bool HighEndSensitivity = false,
    // Languages the other side is likely to speak, for the transcription of their words. Without them the server
    // guesses from the first sounds: a Polish "słucham" came back as Spanish and Hindi.
    IReadOnlyList<string>? TranscriptionLanguages = null);

/// <param name="NonBlocking">The model goes on talking while the call runs, and a SILENT response does not make it speak
/// again (Gemini 4 Live repeated its whole reply after a blocking report_line). Sent only to models that support it.</param>
public sealed record GeminiTool(string Name, string Description, IReadOnlyDictionary<string, GeminiToolParameter> Parameters, IReadOnlyList<string> Required, bool NonBlocking = false);

public sealed record GeminiToolParameter(string Description, IReadOnlyList<string>? Enum = null);

/// <summary>
/// Gemini Live (BidiGenerateContent) wire format, camelCase JSON as in the API reference. Phone audio goes in as
/// PCM16 (16 kHz, raised from the line's 8 kHz) and speech comes back as 24 kHz PCM16, both base64.
/// </summary>
public static class GeminiLiveProtocol
{
    /// <summary>The rate of a phone line.</summary>
    public const int PhoneSampleRate = 8000;
    public const int InputSampleRate = 16000;
    public const int OutputSampleRate = 24000;
    /// <summary>The values of the server's voiceActivity.type.</summary>
    public const string VoiceStarts = "ACTIVITY_START";
    public const string VoiceEnds = "ACTIVITY_END";

    public static string Setup(GeminiSessionSetup setup)
    {
        var model = setup.Model.StartsWith("models/", StringComparison.Ordinal) ? setup.Model : $"models/{setup.Model}";
        var speech = new JsonObject
        {
            ["voiceConfig"] = new JsonObject
            {
                ["prebuiltVoiceConfig"] = new JsonObject { ["voiceName"] = setup.Voice }
            }
        };
        if (!string.IsNullOrWhiteSpace(setup.LanguageCode))
        {
            speech["languageCode"] = setup.LanguageCode;
        }

        var generation = new JsonObject
        {
            ["responseModalities"] = new JsonArray("AUDIO"),
            ["speechConfig"] = speech
        };
        if (!string.IsNullOrWhiteSpace(setup.ThinkingLevel))
        {
            generation["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = setup.ThinkingLevel.Trim().ToUpperInvariant() };
        }

        var declarations = new JsonArray();
        foreach (var tool in setup.Tools)
        {
            var properties = new JsonObject();
            foreach (var (name, parameter) in tool.Parameters)
            {
                var property = new JsonObject { ["type"] = "STRING", ["description"] = parameter.Description };
                if (parameter.Enum is { Count: > 0 } values)
                {
                    property["enum"] = new JsonArray(values.Select(value => (JsonNode)value).ToArray());
                }

                properties[name] = property;
            }

            var declaration = new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["parameters"] = new JsonObject
                {
                    ["type"] = "OBJECT",
                    ["properties"] = properties,
                    ["required"] = new JsonArray(tool.Required.Select(value => (JsonNode)value).ToArray())
                }
            };
            if (tool.NonBlocking && SupportsNonBlocking(setup.Model))
            {
                declaration["behavior"] = "NON_BLOCKING";
            }

            declarations.Add(declaration);
        }

        var body = new JsonObject
        {
            ["model"] = model,
            ["generationConfig"] = generation,
            ["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray(new JsonObject { ["text"] = setup.SystemInstruction })
            },
            ["inputAudioTranscription"] = setup.TranscriptionLanguages is { Count: > 0 } languages
                ? new JsonObject { ["languageCodes"] = new JsonArray(languages.Select(code => (JsonNode)code).ToArray()) }
                : new JsonObject(),
            ["outputAudioTranscription"] = new JsonObject(),
            // Without compression an audio session stops after about 15 minutes; a call may run for 40.
            ["contextWindowCompression"] = new JsonObject { ["slidingWindow"] = new JsonObject() },
            // Lets the bridge reconnect to the same conversation when the server sends goAway.
            ["sessionResumption"] = string.IsNullOrWhiteSpace(setup.ResumptionHandle)
                ? new JsonObject()
                : new JsonObject { ["handle"] = setup.ResumptionHandle }
        };
        // How long the other side must be quiet before the model answers, and how easily a sound counts as speech.
        // Left out, the server uses its defaults (about 800 ms of silence).
        var detection = new JsonObject();
        if (setup.SilenceDurationMs is > 0)
        {
            detection["silenceDurationMs"] = setup.SilenceDurationMs.Value;
        }

        if (setup.LowStartSensitivity)
        {
            detection["startOfSpeechSensitivity"] = "START_SENSITIVITY_LOW";
        }

        if (setup.HighEndSensitivity)
        {
            detection["endOfSpeechSensitivity"] = "END_SENSITIVITY_HIGH";
        }

        if (detection.Count > 0)
        {
            body["realtimeInputConfig"] = new JsonObject { ["automaticActivityDetection"] = detection };
        }

        var tools = new JsonArray();
        if (declarations.Count > 0)
        {
            tools.Add(new JsonObject { ["functionDeclarations"] = declarations });
        }

        // Public facts a task can need (weather, opening hours, an address) are looked up, not asked of the client.
        if (setup.GoogleSearch)
        {
            tools.Add(new JsonObject { ["googleSearch"] = new JsonObject() });
        }

        if (tools.Count > 0)
        {
            body["tools"] = tools;
        }

        return new JsonObject { ["setup"] = body }.ToJsonString();
    }

    /// <summary>Gemini 4 Live documents non-blocking function calls; older Live models are left as they were.</summary>
    public static bool SupportsNonBlocking(string model) =>
        model.Replace("models/", "", StringComparison.Ordinal).StartsWith("gemini-4", StringComparison.OrdinalIgnoreCase);

    public static string Audio(ReadOnlySpan<byte> pcm16, int sampleRate = InputSampleRate) =>
        new JsonObject
        {
            ["realtimeInput"] = new JsonObject
            {
                ["audio"] = new JsonObject
                {
                    ["data"] = Convert.ToBase64String(pcm16),
                    ["mimeType"] = "audio/pcm;rate=" + sampleRate.ToString(System.Globalization.CultureInfo.InvariantCulture)
                }
            }
        }.ToJsonString();

    /// <summary>A note to the model in the middle of the live conversation (user answers, keypad events, silence checks).</summary>
    /// <summary>
    /// Tells the server the audio has paused, which flushes what it holds; the next audio message reopens the stream.
    /// Sent only with the server's own voice detection on.
    /// </summary>
    public static string AudioStreamEnd() =>
        new JsonObject { ["realtimeInput"] = new JsonObject { ["audioStreamEnd"] = true } }.ToJsonString();

    public static string Text(string text) =>
        new JsonObject { ["realtimeInput"] = new JsonObject { ["text"] = text } }.ToJsonString();

    /// <param name="scheduling">WHEN_IDLE, SILENT or null (model default). Ignored by models with blocking tools.</param>
    public static string ToolResponse(string id, string name, string result, string? scheduling = null)
    {
        var item = new JsonObject
        {
            ["id"] = id,
            ["name"] = name,
            ["response"] = new JsonObject { ["result"] = result }
        };
        // Beside "response", as the API reference defines it (the guide's samples put it inside). Without it the default,
        // WHEN_IDLE, asks the model to speak again after its reply.
        if (!string.IsNullOrWhiteSpace(scheduling))
        {
            item["scheduling"] = scheduling;
        }

        return new JsonObject
        {
            ["toolResponse"] = new JsonObject
            {
                ["functionResponses"] = new JsonArray(item)
            }
        }.ToJsonString();
    }

    public static GeminiServerMessage Parse(ReadOnlySpan<byte> json)
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new GeminiServerMessage();
        }

        var audio = new List<byte[]>();
        var calls = new List<GeminiFunctionCall>();
        var cancelled = new List<string>();
        bool interrupted = false, turnComplete = false, generationComplete = false, waitingForInput = false;
        string? input = null, output = null, goAway = null, handle = null, error = null, voiceActivity = null;
        int? promptTokens = null, responseTokens = null;
        GeminiTurnUsage? turnUsage = null;

        if (root.TryGetProperty("serverContent", out var content) && content.ValueKind == JsonValueKind.Object)
        {
            if (content.TryGetProperty("modelTurn", out var turn) &&
                turn.TryGetProperty("parts", out var parts) &&
                parts.ValueKind == JsonValueKind.Array)
            {
                foreach (var part in parts.EnumerateArray())
                {
                    if (part.TryGetProperty("inlineData", out var inline) &&
                        inline.TryGetProperty("data", out var data) &&
                        data.ValueKind == JsonValueKind.String &&
                        (!inline.TryGetProperty("mimeType", out var mime) ||
                         mime.GetString()?.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) != false))
                    {
                        audio.Add(Convert.FromBase64String(data.GetString() ?? ""));
                    }
                }
            }

            interrupted = Flag(content, "interrupted");
            turnComplete = Flag(content, "turnComplete");
            generationComplete = Flag(content, "generationComplete");
            waitingForInput = Flag(content, "waitingForInput");
            input = TranscriptionText(content, "inputTranscription");
            output = TranscriptionText(content, "outputTranscription");
        }

        if (root.TryGetProperty("toolCall", out var toolCall) &&
            toolCall.TryGetProperty("functionCalls", out var functionCalls) &&
            functionCalls.ValueKind == JsonValueKind.Array)
        {
            foreach (var call in functionCalls.EnumerateArray())
            {
                var args = new Dictionary<string, string>(StringComparer.Ordinal);
                if (call.TryGetProperty("args", out var argsElement) && argsElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in argsElement.EnumerateObject())
                    {
                        args[property.Name] = property.Value.ValueKind == JsonValueKind.String
                            ? property.Value.GetString() ?? ""
                            : property.Value.GetRawText();
                    }
                }

                calls.Add(new GeminiFunctionCall(String(call, "id") ?? "", String(call, "name") ?? "", args));
            }
        }

        if (root.TryGetProperty("toolCallCancellation", out var cancellation) &&
            cancellation.TryGetProperty("ids", out var ids) &&
            ids.ValueKind == JsonValueKind.Array)
        {
            cancelled.AddRange(ids.EnumerateArray()
                .Where(id => id.ValueKind == JsonValueKind.String)
                .Select(id => id.GetString() ?? ""));
        }

        if (root.TryGetProperty("voiceActivity", out var activity))
        {
            voiceActivity = String(activity, "type") ?? "";
        }

        if (root.TryGetProperty("goAway", out var goAwayElement))
        {
            goAway = String(goAwayElement, "timeLeft") ?? "";
        }

        if (root.TryGetProperty("sessionResumptionUpdate", out var resumption) &&
            Flag(resumption, "resumable") &&
            String(resumption, "newHandle") is { Length: > 0 } newHandle)
        {
            handle = newHandle;
        }

        if (root.TryGetProperty("usageMetadata", out var usage) && usage.ValueKind == JsonValueKind.Object)
        {
            promptTokens = Int(usage, "promptTokenCount");
            responseTokens = Int(usage, "responseTokenCount");
            var (audioIn, textIn) = ByModality(usage, "promptTokensDetails", promptTokens ?? 0);
            var (audioOut, textOut) = ByModality(usage, "responseTokensDetails", responseTokens ?? 0);
            turnUsage = new GeminiTurnUsage(audioIn, textIn, audioOut, textOut + (Int(usage, "thoughtsTokenCount") ?? 0));
        }

        if (root.TryGetProperty("error", out var errorElement))
        {
            error = errorElement.ValueKind == JsonValueKind.Object
                ? String(errorElement, "message") ?? errorElement.GetRawText()
                : errorElement.ToString();
        }

        return new GeminiServerMessage
        {
            SetupComplete = root.TryGetProperty("setupComplete", out _),
            Audio = audio,
            Interrupted = interrupted,
            TurnComplete = turnComplete,
            GenerationComplete = generationComplete,
            InputTranscription = input,
            OutputTranscription = output,
            FunctionCalls = calls,
            CancelledCallIds = cancelled,
            GoAwayTimeLeft = goAway,
            ResumptionHandle = handle,
            PromptTokens = promptTokens,
            ResponseTokens = responseTokens,
            Usage = turnUsage,
            Error = error,
            VoiceActivity = voiceActivity,
            WaitingForInput = waitingForInput
        };
    }

    private static bool Flag(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.True;

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    // Audio and the rest (text, and any tokens the breakdown leaves out of the total).
    private static (long Audio, long Text) ByModality(JsonElement usage, string name, long total)
    {
        long audio = 0, listed = 0;
        if (usage.TryGetProperty(name, out var details) && details.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in details.EnumerateArray())
            {
                var count = Int(item, "tokenCount") ?? 0;
                listed += count;
                if (string.Equals(String(item, "modality"), "AUDIO", StringComparison.OrdinalIgnoreCase))
                {
                    audio += count;
                }
            }
        }

        return (audio, Math.Max(total, listed) - audio);
    }

    private static int? Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    private static string? TranscriptionText(JsonElement content, string name) =>
        content.TryGetProperty(name, out var transcription) ? String(transcription, "text") : null;
}
