using System.Net.Http.Headers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public sealed class TwilioCallService
{
    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<TwilioOptions> _options;

    public TwilioCallService(HttpClient httpClient, IOptionsMonitor<TwilioOptions> options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public bool IsConfigured => _options.CurrentValue.IsConfigured;

    /// <param name="to">Where to call instead of the call's phone number: "client:..." rings a browser for a trial call.</param>
    /// <param name="timeLimitSeconds">Twilio hangs up by itself after this long (trial calls are short and free).</param>
    public async Task<string> StartCallAsync(
        CallSession call,
        CancellationToken cancellationToken,
        string? to = null,
        int? timeLimitSeconds = null)
    {
        var options = _options.CurrentValue;
        if (!IsConfigured)
        {
            throw new InvalidOperationException(
                "Twilio is not configured. Set Twilio:Enabled, AccountSid, AuthToken, FromNumber, and PublicBaseUrl before starting real calls.");
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{options.AccountSid}/Calls.json");
        request.Headers.Authorization = CreateBasicAuthentication(options);
        var destination = to ?? call.PhoneNumber;
        var byoc = ByocRoute.For(options, destination);
        var parameters = new List<KeyValuePair<string, string>>
        {
            new("To", destination),
            new("From", byoc?.From ?? CallerNumbers.PickFor(options.FromNumber, call.PhoneNumber)),
            new KeyValuePair<string, string>("Url", $"{PublicBaseUrl(options)}/twilio/voice?callId={call.Id}"),
            new KeyValuePair<string, string>("Method", "POST"),
            new KeyValuePair<string, string>("StatusCallback", $"{PublicBaseUrl(options)}/twilio/status?callId={call.Id}"),
            new KeyValuePair<string, string>("StatusCallbackMethod", "POST"),
            new KeyValuePair<string, string>("StatusCallbackEvent", "initiated"),
            new KeyValuePair<string, string>("StatusCallbackEvent", "ringing"),
            new KeyValuePair<string, string>("StatusCallbackEvent", "answered"),
            new KeyValuePair<string, string>("StatusCallbackEvent", "completed")
        };
        if (byoc is { } route)
        {
            // The phone leg goes out through the carrier's SIP trunk (Telnyx); everything else stays on Twilio.
            parameters.Add(new("Byoc", route.TrunkSid));
        }

        if (timeLimitSeconds is { } limit)
        {
            parameters.Add(new("TimeLimit", limit.ToString(CultureInfo.InvariantCulture)));
        }

        request.Content = new FormUrlEncodedContent(parameters);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var payload = await ReadTwilioResponseAsync(response, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw TwilioApiException.FromResponse(response, payload);
        }

        if (string.IsNullOrWhiteSpace(payload.Sid))
        {
            throw new TwilioApiException(
                "Twilio response did not include Call SID.",
                (int)response.StatusCode,
                payload.Code,
                payload.MoreInfo);
        }

        return payload.Sid;
    }

    public async Task CheckCredentialsAsync(CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        if (!IsConfigured)
        {
            throw new InvalidOperationException(
                "Twilio is not configured. Set Twilio:Enabled, AccountSid, AuthToken, FromNumber, and PublicBaseUrl before checking credentials.");
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://api.twilio.com/2010-04-01/Accounts/{options.AccountSid}.json");
        request.Headers.Authorization = CreateBasicAuthentication(options);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var payload = await ReadTwilioResponseAsync(response, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw TwilioApiException.FromResponse(response, payload);
        }
    }

    public async Task EndCallAsync(CallSession call, CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        if (!IsConfigured || string.IsNullOrWhiteSpace(call.TwilioCallSid))
        {
            return;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{options.AccountSid}/Calls/{call.TwilioCallSid}.json");
        request.Headers.Authorization = CreateBasicAuthentication(options);
        request.Content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("Status", "completed")
        ]);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// What Twilio billed per day and category (usage records), between two dates. The account-level truth:
    /// per-call prices often stay empty, the bill does not.
    /// </summary>
    public async Task<IReadOnlyList<TwilioUsageRecord>> GetDailyUsageAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        var records = new List<TwilioUsageRecord>();
        if (!IsConfigured)
        {
            return records;
        }

        var path = $"/2010-04-01/Accounts/{options.AccountSid}/Usage/Records/Daily.json?StartDate={from:yyyy-MM-dd}&EndDate={to:yyyy-MM-dd}&PageSize=1000";
        for (var page = 0; page < 20 && path is not null; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.twilio.com" + path);
            request.Headers.Authorization = CreateBasicAuthentication(options);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw TwilioApiException.FromResponse(response, ParseTwilioApiResponse(json, false));
            }

            using var document = JsonDocument.Parse(json);
            foreach (var item in document.RootElement.GetProperty("usage_records").EnumerateArray())
            {
                static decimal Number(JsonElement element, string name) =>
                    element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null &&
                    decimal.TryParse(value.ToString(), NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var number)
                        ? number
                        : 0m;
                var category = GetString(item, "category") ?? "";
                var price = Number(item, "price");
                var usage = Number(item, "usage");
                if (category.Length == 0 || (price == 0 && usage == 0) || !DateOnly.TryParse(GetString(item, "start_date"), CultureInfo.InvariantCulture, out var day))
                {
                    continue;
                }

                records.Add(new TwilioUsageRecord(day, category, usage, GetString(item, "usage_unit"), price, (GetString(item, "price_unit") ?? "usd").ToUpperInvariant()));
            }

            path = document.RootElement.TryGetProperty("next_page_uri", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
        }

        return records;
    }

    /// <summary>The call as Twilio has it: from, to, seconds and its price, when Twilio has set one (often it never does).</summary>
    public async Task<TwilioCallRecord?> GetCallRecordAsync(string callSid, CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        if (!IsConfigured || string.IsNullOrWhiteSpace(callSid))
        {
            return null;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://api.twilio.com/2010-04-01/Accounts/{options.AccountSid}/Calls/{Uri.EscapeDataString(callSid)}.json");
        request.Headers.Authorization = CreateBasicAuthentication(options);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw TwilioApiException.FromResponse(response, ParseTwilioApiResponse(json, false));
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        decimal? price = decimal.TryParse(GetString(root, "price"), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? Math.Abs(parsed) : null;
        return new TwilioCallRecord(
            GetString(root, "from") ?? "",
            GetString(root, "to") ?? "",
            GetString(root, "status") ?? "",
            long.TryParse(GetString(root, "duration"), out var seconds) ? seconds : 0,
            price,
            (GetString(root, "price_unit") ?? "USD").ToUpperInvariant());
    }

    /// <summary>
    /// Twilio's per-minute price for this account from one number to another (Pricing API v2): the price list the
    /// call is billed at, for the exact route (the caller's country matters: a Czech number calls Poland far cheaper).
    /// </summary>
    public async Task<decimal?> GetOutboundRateAsync(string from, string to, CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        if (!IsConfigured || !to.StartsWith('+'))
        {
            return null;
        }

        var url = $"https://pricing.twilio.com/v2/Voice/Numbers/{Uri.EscapeDataString(to)}" +
            (from.StartsWith('+') ? $"?OriginationNumber={Uri.EscapeDataString(from)}" : "");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = CreateBasicAuthentication(options);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw TwilioApiException.FromResponse(response, ParseTwilioApiResponse(json, false));
        }

        return ReadOutboundRate(json);
    }

    public static decimal? ReadOutboundRate(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("outbound_call_prices", out var prices) || prices.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        // One entry per number type the destination can be; for a given number Twilio returns its own.
        return prices.EnumerateArray()
            .Select(item => decimal.TryParse(GetString(item, "current_price", "base_price"), NumberStyles.Number, CultureInfo.InvariantCulture, out var rate) ? rate : (decimal?)null)
            .Where(rate => rate is not null)
            .Max();
    }

    public async Task<TwilioCallCost?> GetCallCostAsync(string callSid, CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        if (!IsConfigured || string.IsNullOrWhiteSpace(callSid))
        {
            return null;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://api.twilio.com/2010-04-01/Accounts/{options.AccountSid}/Calls/{callSid}.json");
        request.Headers.Authorization = CreateBasicAuthentication(options);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var payload = ParseTwilioApiResponse(json, response.IsSuccessStatusCode);
            throw TwilioApiException.FromResponse(response, payload);
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var price = GetString(root, "price", "Price");
        if (string.IsNullOrWhiteSpace(price) ||
            !decimal.TryParse(price, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedPrice))
        {
            return null;
        }

        return new TwilioCallCost(
            parsedPrice,
            GetString(root, "price_unit", "PriceUnit") ?? "USD",
            GetString(root, "duration", "Duration"),
            GetString(root, "status", "Status"));
    }

    private static AuthenticationHeaderValue CreateBasicAuthentication(TwilioOptions options) =>
        new("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"{options.AccountSid}:{options.AuthToken}")));

    private static string PublicBaseUrl(TwilioOptions options) => options.PublicBaseUrl.TrimEnd('/');

    private static async Task<TwilioApiResponse> ReadTwilioResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
        {
            return new TwilioApiResponse(null, null, null, null, null);
        }

        try
        {
            return ParseTwilioApiResponse(json, response.IsSuccessStatusCode);
        }
        catch (JsonException)
        {
            return new TwilioApiResponse(null, response.IsSuccessStatusCode ? null : json, null, null, null);
        }
    }

    private static TwilioApiResponse ParseTwilioApiResponse(string json, bool success)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new TwilioApiResponse(null, null, null, null, null);
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new TwilioApiResponse(
            GetString(root, "sid", "Sid"),
            GetString(root, "message", "Message"),
            GetInt(root, "code", "Code"),
            GetString(root, "more_info", "moreInfo", "MoreInfo"),
            GetInt(root, "status", "Status"));
    }

    private static string? GetString(JsonElement root, params string[] names)
    {
        foreach (var name in names)
        {
            if (root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String)
            {
                return element.GetString();
            }
        }

        return null;
    }

    private static int? GetInt(JsonElement root, params string[] names)
    {
        foreach (var name in names)
        {
            if (!root.TryGetProperty(name, out var element))
            {
                continue;
            }

            if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var value))
            {
                return value;
            }

            if (element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), out value))
            {
                return value;
            }
        }

        return null;
    }

    internal sealed record TwilioApiResponse(
        string? Sid,
        string? Message,
        int? Code,
        string? MoreInfo,
        int? Status);
}

public sealed record TwilioCallRecord(string From, string To, string Status, long DurationSeconds, decimal? Price, string PriceUnit);

public sealed record TwilioUsageRecord(DateOnly Day, string Category, decimal Usage, string? UsageUnit, decimal Price, string PriceUnit);

public sealed record TwilioCallCost(
    decimal Price,
    string PriceUnit,
    string? Duration,
    string? Status);

public sealed class TwilioApiException : Exception
{
    public TwilioApiException(string message, int statusCode, int? twilioCode, string? moreInfo)
        : base(message)
    {
        StatusCode = statusCode;
        TwilioCode = twilioCode;
        MoreInfo = moreInfo;
    }

    public int StatusCode { get; }
    public int? TwilioCode { get; }
    public string? MoreInfo { get; }

    internal static TwilioApiException FromResponse(HttpResponseMessage response, TwilioCallService.TwilioApiResponse payload)
    {
        var message = payload.Message;
        var code = payload.Code;
        var moreInfo = payload.MoreInfo;
        var statusCode = (int)response.StatusCode;

        if (statusCode == StatusCodes.Status401Unauthorized ||
            string.Equals(message, "Authenticate", StringComparison.OrdinalIgnoreCase))
        {
            message = "Twilio не принял Account SID/Auth Token. Проверьте, что Auth Token взят из того же Twilio project/account, что и Account SID.";
        }
        else if (string.IsNullOrWhiteSpace(message))
        {
            message = $"Twilio returned HTTP {statusCode}.";
        }

        return new TwilioApiException(message, statusCode, code, moreInfo);
    }
}

public sealed class TwilioRequestValidator(IOptionsMonitor<TwilioOptions> options)
{
    public bool IsValid(HttpRequest request, IFormCollection form)
    {
        var current = options.CurrentValue;
        if (!current.IsConfigured || !current.ValidateSignatures)
        {
            return true;
        }

        var signature = request.Headers["X-Twilio-Signature"].ToString();
        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var publicUrl = $"{current.PublicBaseUrl.TrimEnd('/')}{request.Path}{request.QueryString}";
        var data = new StringBuilder(publicUrl);
        foreach (var item in form.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            foreach (var value in item.Value.OrderBy(value => value, StringComparer.Ordinal))
            {
                data.Append(item.Key).Append(value);
            }
        }

        return HasValidSignature(data.ToString(), signature, current.AuthToken);
    }

    public bool IsValidWebSocket(HttpRequest request)
    {
        var current = options.CurrentValue;
        if (!current.IsConfigured || !current.ValidateSignatures)
        {
            return true;
        }

        var signature = request.Headers["x-twilio-signature"].ToString();
        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var publicUrl = current.PublicBaseUrl.TrimEnd('/')
            .Replace("https://", "wss://", StringComparison.OrdinalIgnoreCase)
            .Replace("http://", "ws://", StringComparison.OrdinalIgnoreCase);
        publicUrl += $"{request.Path}{request.QueryString}";
        return HasValidSignature(publicUrl, signature, current.AuthToken);
    }

    private static bool HasValidSignature(string payload, string signature, string authToken)
    {
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(authToken));
        var expected = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(signature),
            Encoding.ASCII.GetBytes(expected));
    }
}

public static class TwimlFactory
{
    public static string CreateConversationRelay(CallSession call, TwilioOptions options, string? userVoice = null)
    {
        var voice = options.VoiceFor(userVoice);
        var voiceLanguage = options.UserVoices.FirstOrDefault(item => item.Id == voice)?.Language;
        var relayUrl = options.PublicBaseUrl.TrimEnd('/')
            .Replace("https://", "wss://", StringComparison.OrdinalIgnoreCase)
            .Replace("http://", "ws://", StringComparison.OrdinalIgnoreCase);
        relayUrl += "/twilio/conversation-relay";

        // No canned greeting: the agent decides what to say once it knows whether a person,
        // a menu, a queue or voicemail answered.
        var relay = new XElement("ConversationRelay",
            new XAttribute("url", relayUrl),
            new XAttribute("language", TwilioRelayLanguage(call.Language)),
            new XAttribute("dtmfDetection", "true"),
            new XAttribute("partialPrompts", "true"),
            new XAttribute("ignoreBackchannel", "true"),
            new XAttribute("profanityFilter", options.ProfanityFilter ? "true" : "false"),
            new XAttribute("preemptible", "true"));
        AddIfSet(relay, "interruptSensitivity", options.InterruptSensitivity);
        AddIfSet(relay, "reportInputDuringAgentSpeech", options.ReportInputDuringAgentSpeech);
        if (options.EchoPromptFiltering)
        {
            relay.Add(new XAttribute("echoPromptFiltering", "true"));
        }

        if (options.TurnDetection)
        {
            relay.Add(new XAttribute("turnDetection", "true"));
        }

        var elevenLabs = ElevenLabsVoices.IsUsed(options);
        var callLanguage = TwilioRelayLanguage(call.Language);
        if (elevenLabs)
        {
            relay.Add(new XAttribute("ttsProvider", "ElevenLabs"));
            relay.Add(new XAttribute("voice", ElevenLabsVoices.For(callLanguage, callLanguage, voice, options.ElevenLabsModel, voiceLanguage)));
            // Numbers, dates and prices are read the way people say them.
            relay.Add(new XAttribute("elevenlabsTextNormalization", "on"));
        }
        else
        {
            AddIfSet(relay, "ttsProvider", options.TtsProvider);
            AddIfSet(relay, "voice", voice);
        }
        if (string.IsNullOrWhiteSpace(options.TranscriptionProvider) &&
            string.IsNullOrWhiteSpace(options.SpeechModel) &&
            options.FluxForSupportedLanguages &&
            IsFluxLanguage(TwilioRelayLanguage(call.Language)))
        {
            relay.Add(new XAttribute("transcriptionProvider", "Deepgram"));
            relay.Add(new XAttribute("speechModel", "flux"));
        }
        else
        {
            AddIfSet(relay, "transcriptionProvider", options.TranscriptionProvider);
            AddIfSet(relay, "speechModel", options.SpeechModel);
        }
        if (options.LanguageSwitching)
        {
            // Speech recognition hears one language at a time. Each language declared here can be
            // switched to in the middle of the call with a single "language" message.
            foreach (var code in CallLanguages.Supported)
            {
                var language = new XElement("Language", new XAttribute("code", code));
                if (elevenLabs)
                {
                    language.Add(new XAttribute("ttsProvider", "ElevenLabs"));
                    language.Add(new XAttribute("voice", ElevenLabsVoices.For(code, callLanguage, voice, options.ElevenLabsModel, voiceLanguage)));
                }
                else
                {
                    AddIfSet(language, "ttsProvider", options.TtsProvider);
                    AddIfSet(language, "voice", voice);
                }
                if (string.IsNullOrWhiteSpace(options.TranscriptionProvider) &&
                    string.IsNullOrWhiteSpace(options.SpeechModel))
                {
                    language.Add(new XAttribute("transcriptionProvider", "Deepgram"));
                    language.Add(new XAttribute("speechModel",
                        options.FluxForSupportedLanguages && IsFluxLanguage(code) ? "flux" : "nova-3-general"));
                }
                else
                {
                    AddIfSet(language, "transcriptionProvider", options.TranscriptionProvider);
                    AddIfSet(language, "speechModel", options.SpeechModel);
                }

                relay.Add(language);
            }
        }

        relay.Add(new XElement("Parameter",
            new XAttribute("name", "callId"),
            new XAttribute("value", call.Id)));

        var response = new XElement("Response", new XElement("Connect", relay));

        return new XDocument(new XDeclaration("1.0", "UTF-8", null), response).ToString();
    }

    private static void AddIfSet(XElement element, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            element.Add(new XAttribute(name, value.Trim()));
        }
    }

    public static string WelcomeGreeting(string language) => language.Split('-')[0].ToLowerInvariant() switch
    {
        "ru" => "Здравствуйте. Я ИИ-ассистент и звоню по поручению пользователя. Разговор может быть расшифрован.",
        "uk" => "Вітаю. Я ШІ-помічник і телефоную за дорученням користувача. Розмову може бути розшифровано.",
        "pl" => "Dzień dobry. Jestem asystentem AI i dzwonię w imieniu użytkownika. Rozmowa może być transkrybowana.",
        "de" => "Guten Tag. Ich bin ein KI-Assistent und rufe im Namen eines Nutzers an. Das Gespräch kann transkribiert werden.",
        "es" => "Hola. Soy un asistente de inteligencia artificial y llamo en nombre de un usuario. La conversación puede ser transcrita.",
        "fr" => "Bonjour. Je suis un assistant IA et j'appelle au nom d'un utilisateur. La conversation peut être transcrite.",
        "it" => "Buongiorno. Sono un assistente IA e chiamo per conto di un utente. La conversazione potrebbe essere trascritta.",
        "nl" => "Goedendag. Ik ben een AI-assistent en bel namens een gebruiker. Het gesprek kan worden uitgeschreven.",
        "sv" => "Hej. Jag är en AI-assistent och ringer för en användares räkning. Samtalet kan komma att transkriberas.",
        "da" => "Goddag. Jeg er en AI-assistent og ringer på vegne af en bruger. Samtalen kan blive transskriberet.",
        "nb" or "no" => "Hei. Jeg er en KI-assistent og ringer på vegne av en bruker. Samtalen kan bli transkribert.",
        "cs" => "Dobrý den. Jsem asistent AI a volám jménem uživatele. Hovor může být přepsán.",
        _ => "Hello. I am an AI assistant calling on behalf of a user. This conversation may be transcribed."
    };

    // Languages of Deepgram Flux Multilingual (April 2026). Polish, Ukrainian and Czech are not among them.
    private static readonly HashSet<string> FluxLanguages =
        new(StringComparer.OrdinalIgnoreCase) { "en", "es", "fr", "de", "hi", "ru", "pt", "ja", "it", "nl" };

    public static bool IsFluxLanguage(string language) =>
        FluxLanguages.Contains(language.Split('-')[0]);

    private static string TwilioRelayLanguage(string language) =>
        string.IsNullOrWhiteSpace(language) ||
        language.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? "en-US"
            : language;
}

public static class TwilioStatusMapper
{
    public static CallStatus Map(string status) => status.ToLowerInvariant() switch
    {
        "queued" => CallStatus.Queued,
        "initiated" => CallStatus.Calling,
        "ringing" => CallStatus.Ringing,
        "in-progress" => CallStatus.InProgress,
        "completed" => CallStatus.Completed,
        "busy" => CallStatus.Busy,
        "no-answer" => CallStatus.NoAnswer,
        "canceled" => CallStatus.Canceled,
        "failed" => CallStatus.Failed,
        _ => CallStatus.Created
    };
}
