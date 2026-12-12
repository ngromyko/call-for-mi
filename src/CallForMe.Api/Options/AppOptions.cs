namespace CallForMe.Api.Options;

public sealed class TwilioOptions
{
    public const string SectionName = "Twilio";

    public bool Enabled { get; set; }
    public string AccountSid { get; set; } = "";
    public string AuthToken { get; set; } = "";
    public string FromNumber { get; set; } = "";
    public string PublicBaseUrl { get; set; } = "";
    /// <summary>
    /// Twilio BYOC trunk (BY...) whose carrier places the phone leg, Telnyx for cheaper minutes. Empty: Twilio's network.
    /// </summary>
    public string ByocTrunkSid { get; set; } = "";
    /// <summary>Calling codes sent through the BYOC trunk ("+48, +420"); empty sends every destination.</summary>
    public string ByocCountries { get; set; } = "";
    /// <summary>Caller numbers the BYOC carrier accepts (bought or verified there); empty uses <see cref="FromNumber"/>.</summary>
    public string ByocFromNumber { get; set; } = "";
    public bool ValidateSignatures { get; set; } = true;
    public bool? CredentialsValid { get; set; }
    /// <summary>
    /// API key for trial calls into the browser (Twilio Voice SDK). The server creates it itself with the account
    /// credentials the first time a trial call needs it and keeps it in appsettings.Local.json; nobody types or sees it.
    /// </summary>
    public string ApiKeySid { get; set; } = "";
    public string ApiKeySecret { get; set; } = "";

    // Optional ConversationRelay voice settings. Empty means "use Twilio's default".
    public string TtsProvider { get; set; } = "";
    public string Voice { get; set; } = "";
    /// <summary>ElevenLabs model added to every voice: "v4" (Twilio's recommendation), "v4_turbo", "v3_conversational"...</summary>
    public string ElevenLabsModel { get; set; } = "v4";
    /// <summary>ElevenLabs voices a user may pick for their own calls in the account tab.</summary>
    public List<VoiceChoice> Voices { get; set; } = [];
    public string TranscriptionProvider { get; set; } = "";
    public string SpeechModel { get; set; } = "";
    /// <summary>Optional ConversationRelay interruptSensitivity ("low", "medium", "high"): how easily the other side's sound cuts the assistant off. Empty = Twilio default.</summary>
    public string InterruptSensitivity { get; set; } = "";
    /// <summary>Twilio drops the assistant's own voice when it leaks back into the microphone.</summary>
    public bool EchoPromptFiltering { get; set; } = true;
    /// <summary>Twilio's turn detection model: waits for the end of a thought, not just a pause. Off unless set.</summary>
    public bool TurnDetection { get; set; }
    /// <summary>
    /// Use Deepgram Flux for speech recognition when the call language is one Flux supports
    /// (it hears short words like "не" better and knows when the person finished). Other
    /// languages keep Twilio's default model. Ignored when TranscriptionProvider/SpeechModel are set.
    /// </summary>
    public bool FluxForSupportedLanguages { get; set; } = true;
    /// <summary>Twilio masks swear words in recognised speech unless this is off. Off: the transcript keeps what was said.</summary>
    public bool ProfanityFilter { get; set; }

    /// <summary>
    /// Declares every supported language on the line so the assistant can move the call to the language
    /// the other side really speaks. Turn off if Twilio rejects the call instructions.
    /// </summary>
    public bool LanguageSwitching { get; set; } = true;
    /// <summary>
    /// Whether caller speech and keypad presses reach us while the assistant is talking: none, dtmf, speech or any.
    /// Twilio's default is none, which silently drops whatever the person says over a reply that is not interrupted.
    /// </summary>
    public string ReportInputDuringAgentSpeech { get; set; } = "any";

    /// <summary>Voices users can choose from; only ElevenLabs voices speak every call language.</summary>
    public IReadOnlyList<VoiceChoice> UserVoices =>
        !Services.ElevenLabsVoices.IsUsed(this) ? []
        : Voices.Any(item => !string.IsNullOrWhiteSpace(item.Id))
            ? Voices.Where(item => !string.IsNullOrWhiteSpace(item.Id)).ToList()
            : Services.ElevenLabsVoices.DefaultChoices;

    /// <summary>The user's voice when it is still on the list, otherwise the one set for everyone.</summary>
    public string VoiceFor(string? userVoice) =>
        !string.IsNullOrWhiteSpace(userVoice) && UserVoices.Any(item => item.Id == userVoice)
            ? userVoice
            : Voice;

    public bool IsConfigured =>
        Enabled &&
        !string.IsNullOrWhiteSpace(AccountSid) &&
        !string.IsNullOrWhiteSpace(AuthToken) &&
        !string.IsNullOrWhiteSpace(FromNumber) &&
        HasUsablePublicBaseUrl;

    public IReadOnlyList<string> Missing()
    {
        var missing = new List<string>();
        if (!Enabled) missing.Add("Twilio:Enabled");
        if (string.IsNullOrWhiteSpace(AccountSid)) missing.Add("Twilio:AccountSid");
        if (string.IsNullOrWhiteSpace(AuthToken)) missing.Add("Twilio:AuthToken");
        if (string.IsNullOrWhiteSpace(FromNumber)) missing.Add("Twilio:FromNumber");
        if (!HasUsablePublicBaseUrl) missing.Add("Twilio:PublicBaseUrl");
        return missing;
    }

    private bool HasUsablePublicBaseUrl => IsUsablePublicBaseUrl(PublicBaseUrl);

    public static bool IsUsablePublicBaseUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        !uri.Host.Contains("replace-with", StringComparison.OrdinalIgnoreCase) &&
        !uri.Host.EndsWith(".example", StringComparison.OrdinalIgnoreCase) &&
        !uri.IsLoopback;
}

public sealed class VoiceChoice
{
    public string Name { get; set; } = "";
    public string Id { get; set; } = "";
    /// <summary>The language the voice is a native speaker of, such as "ru-RU"; empty for a voice used in any language.</summary>
    public string Language { get; set; } = "";
}

public sealed class AiOptions
{
    public const string SectionName = "AI";

    public const string OpenAi = "openai";
    public const string Anthropic = "anthropic";
    public const string DefaultOpenAiModel = "gpt-6-luna";
    public const string DefaultAnthropicModel = "claude-haiku-5-5";

    public bool Enabled { get; set; }
    /// <summary>"openai" (Responses API) or "anthropic" (Claude Messages API). Empty = guessed from the key.</summary>
    public string Provider { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>OpenAI-compatible endpoint, or a custom Claude endpoint. Empty = the provider's default.</summary>
    public string BaseUrl { get; set; } = "";
    /// <summary>
    /// Optional reasoning effort for the live-call decisions. OpenAI: e.g. "none", "minimal", "low".
    /// Claude: "low", "medium" or "high" turns thinking on at that effort; empty keeps thinking off for the fastest reply.
    /// </summary>
    public string ReasoningEffort { get; set; } = "";

    public bool IsAnthropic => string.Equals(Provider, Anthropic, StringComparison.OrdinalIgnoreCase);

    /// <summary>Fills in the provider (from the key shape), the model and the endpoint when they are not set.</summary>
    public void Normalize()
    {
        var provider = Provider?.Trim().ToLowerInvariant();
        Provider = provider switch
        {
            Anthropic or "claude" => Anthropic,
            OpenAi => OpenAi,
            _ => ApiKey.StartsWith("sk-ant-", StringComparison.Ordinal) ? Anthropic : OpenAi
        };
        if (string.IsNullOrWhiteSpace(Model) ||
            (IsAnthropic && Model.StartsWith("gpt", StringComparison.OrdinalIgnoreCase)))
        {
            Model = IsAnthropic ? DefaultAnthropicModel : DefaultOpenAiModel;
        }

        if (IsAnthropic)
        {
            if (BaseUrl.Contains("openai.com", StringComparison.OrdinalIgnoreCase))
            {
                BaseUrl = "";
            }
        }
        else if (string.IsNullOrWhiteSpace(BaseUrl))
        {
            BaseUrl = "https://api.openai.com/v1";
        }
    }

    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(ApiKey);

    public IReadOnlyList<string> Missing()
    {
        var missing = new List<string>();
        if (!Enabled) missing.Add("AI:Enabled");
        if (string.IsNullOrWhiteSpace(ApiKey)) missing.Add("AI:ApiKey");
        return missing;
    }
}

public sealed class CallAgentOptions
{
    public const string SectionName = "CallAgent";

    /// <summary>How long to wait for more speech before answering, so split sentences are answered once.</summary>
    public int ReplyDebounceMs { get; set; } = 450;
    /// <summary>If the callee picks up and says nothing, the assistant starts talking after this delay.</summary>
    public int OpeningDelayMs { get; set; } = 2000;
    /// <summary>Gemini engine: how long words of the other side may stay without an answer before the model is told. 0 = off.</summary>
    public int AnswerNudgeMs { get; set; } = 2000;
    /// <summary>
    /// Silence after which the assistant checks whether anyone is still there (each next check waits this much longer).
    /// Was 10: on a phone ten seconds of nothing after a question is long enough for the other side to hang up.
    /// </summary>
    public int SilenceNudgeSeconds { get; set; } = 7;
    public int MaxSilenceNudges { get; set; } = 3;
    /// <summary>Longest time the assistant stays on hold before giving up.</summary>
    public int MaxHoldMinutes { get; set; } = 25;
    public int MaxCallMinutes { get; set; } = 40;
    /// <summary>In manual mode: if the user has not answered after this many seconds, say "one moment, please". 0 turns it off.</summary>
    public int ManualFillerSeconds { get; set; } = 8;

    /// <summary>
    /// A typed trial: the other side is someone reading and typing on a phone, so the assistant waits four
    /// times longer before asking whether anyone is there (and before giving up on the line).
    /// </summary>
    public CallAgentOptions ForTypedTrial()
    {
        var copy = (CallAgentOptions)MemberwiseClone();
        copy.SilenceNudgeSeconds = SilenceNudgeSeconds * 4;
        return copy;
    }
}

public sealed class StorageOptions
{
    public const string SectionName = "Storage";
    public string BillingFilePath { get; set; } = "data/billing.json";
    public string DatabasePath { get; set; } = "data/callforme.db";
    public string LegacyCallsJsonPath { get; set; } = "data/calls.json";
}

// Free credits for a new account, so the first call can be tried before paying. Given only to accounts made
// through Google, Facebook or Telegram sign-in: those are tied to a real account and are harder to farm than a username.
public sealed class ReferralOptions
{
    public const string SectionName = "Referral";

    /// <summary>Credits for the one who invited, once the friend's first payment is confirmed.</summary>
    public decimal ReferrerCredits { get; set; } = 2m;
    /// <summary>Credits on top for the invited friend, with that first payment.</summary>
    public decimal InviteeCredits { get; set; } = 2m;
    /// <summary>The smallest confirmed payment (in credits) that earns the reward.</summary>
    public decimal MinPaymentCredits { get; set; } = 5m;
}

public sealed class WelcomeBonusOptions
{
    public const string SectionName = "WelcomeBonus";

    /// <summary>
    /// Credits put on a new account's balance. Given only while the free first call is off: the free call replaces them.
    /// </summary>
    public decimal Credits { get; set; } = 1m;

    /// <summary>A new Google, Facebook or Telegram account gets one free first call instead of credits.</summary>
    public bool FreeCallEnabled { get; set; } = true;

    /// <summary>How much of that first answered call is free, in seconds, to any destination.</summary>
    public int FreeCallSeconds { get; set; } = 180;

    /// <summary>Seconds of the free first call a new account gets now; 0 when the offer is off.</summary>
    public int EffectiveFreeCallSeconds => FreeCallEnabled && FreeCallSeconds > 0 ? FreeCallSeconds : 0;
}

public sealed class AdminOptions
{
    public const string SectionName = "Admin";

    public string Password { get; set; } = "";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Password);
}

public sealed class GoogleAuthOptions
{
    public const string SectionName = "GoogleAuth";

    // The OAuth "Web application" client ID from Google Cloud. It is public: the browser shows it anyway.
    public string ClientId { get; set; } = "";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId) &&
        ClientId.Trim().EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal);
}

public sealed class MetaConversionsOptions
{
    public const string SectionName = "MetaConversions";

    // The pixel (dataset) id is public: the page's pixel code shows it. The access token stays on the server.
    public string PixelId { get; set; } = "";
    public string AccessToken { get; set; } = "";
    // Events Manager → Test events: while set, events show up there and are not used for ads.
    public string TestEventCode { get; set; } = "";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PixelId) && PixelId.Trim().All(char.IsAsciiDigit) && !string.IsNullOrWhiteSpace(AccessToken);
}

public sealed class FacebookAuthOptions
{
    public const string SectionName = "FacebookAuth";

    // The Meta app ID is public (the browser SDK shows it); the secret stays on the server and signs the Graph calls.
    public string AppId { get; set; } = "";
    public string AppSecret { get; set; } = "";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AppId) &&
        AppId.Trim().All(char.IsAsciiDigit) &&
        !string.IsNullOrWhiteSpace(AppSecret);
}

public sealed class TelegramAuthOptions
{
    public const string SectionName = "TelegramAuth";

    public bool Enabled { get; set; }
    public long ClientId { get; set; }
    public string ClientSecret { get; set; } = "";
    public string BotUsername { get; set; } = "";
    // The bot's Mini App link (https://t.me/<bot>): inside Instagram and Facebook the Telegram button opens it, and the
    // Mini App signs the person in by itself, where Telegram's sign-in page there never hears back from the app.
    public string MiniAppUrl { get; set; } = "";
    public string BotToken { get; set; } = "";
    public int MaxAuthAgeSeconds { get; set; } = 86400;

    public bool IsConfigured =>
        Enabled &&
        ClientId > 0;

    public bool IsLegacyConfigured =>
        Enabled &&
        IsValidBotUsername(BotUsername) &&
        !string.IsNullOrWhiteSpace(BotToken);

    public static bool IsValidBotUsername(string? value)
    {
        var username = (value ?? "").Trim().TrimStart('@');
        return username.Length is >= 5 and <= 32 &&
            username.All(character => char.IsLetterOrDigit(character) || character == '_');
    }
}

public sealed class TonPaymentsOptions
{
    public const string SectionName = "TonPayments";
    private const string ZeroAddress = "EQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    public bool Enabled { get; set; }
    public string WalletAddress { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string ApiBaseUrl { get; set; } = "https://tonapi.io";
    public decimal CreditsPerTon { get; set; } = 1000m;
    public decimal MinTonAmount { get; set; } = 0.1m;
    public int PollIntervalSeconds { get; set; } = 45;
    public int LookbackLimit { get; set; } = 50;

    public bool IsConfigured =>
        Enabled &&
        IsLikelyTonAddress(WalletAddress) &&
        CreditsPerTon > 0 &&
        MinTonAmount > 0;

    public static bool IsLikelyTonAddress(string? value)
    {
        var address = value?.Trim() ?? "";
        if (address.Equals(ZeroAddress, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return address.Length is >= 32 and <= 128 &&
            address.All(character => char.IsLetterOrDigit(character) || character is '_' or '-');
    }
}

public sealed class UsdtPaymentsOptions
{
    public const string SectionName = "UsdtPayments";
    public const string TetherUsdtTonJettonMaster = "EQCxE6mUtQJKFnGfaROTKOt1lZbDiiX1kCixRv7Nw2Id_sDs";

    public bool Enabled { get; set; }
    public string WalletAddress { get; set; } = "";
    public string Network { get; set; } = "TON";
    public string JettonMasterAddress { get; set; } = TetherUsdtTonJettonMaster;
    public decimal CreditsPerUsdt { get; set; } = 100m;
    public decimal MinUsdtAmount { get; set; } = 1m;

    public bool IsConfigured =>
        Enabled &&
        (IsTonNetwork ? TonPaymentsOptions.IsLikelyTonAddress(WalletAddress) : IsLikelyWalletAddress(WalletAddress)) &&
        CreditsPerUsdt > 0 &&
        MinUsdtAmount > 0;

    public bool IsTonNetwork => IsTonNetworkValue(Network);

    public static bool IsTonNetworkValue(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        value.Trim().Equals("TON", StringComparison.OrdinalIgnoreCase) ||
        value.Trim().Equals("TON-USDT", StringComparison.OrdinalIgnoreCase) ||
        value.Trim().Equals("USDT-TON", StringComparison.OrdinalIgnoreCase);

    public static bool IsLikelyWalletAddress(string? value)
    {
        var address = value?.Trim() ?? "";
        return address.Length is >= 24 and <= 128 &&
            address.All(character => char.IsLetterOrDigit(character) || character is '_' or '-' or ':');
    }
}

public sealed class StripePaymentsOptions
{
    public const string SectionName = "StripePayments";

    /// <summary>Two-decimal currencies the card page can charge in. "pln" is the one that lets Stripe offer BLIK.</summary>
    public static readonly string[] SupportedCurrencies = ["pln", "eur", "usd", "gbp", "czk", "uah", "cad", "aud", "chf", "sek", "nok", "dkk"];

    public bool Enabled { get; set; }
    public string SecretKey { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
    /// <summary>Currency the customer pays in. Credits themselves stay in USD.</summary>
    public string Currency { get; set; } = "pln";
    /// <summary>Price of one credit in <see cref="Currency"/>.</summary>
    public decimal PricePerCredit { get; set; } = 4m;
    /// <summary>
    /// Price of one credit in US dollars for a customer who pays in a currency other than <see cref="Currency"/>: the one
    /// their app shows prices in. Dollars are charged as they are, any other currency at the day's exchange rate.
    /// 0 turns this off and everyone pays in <see cref="Currency"/>.
    /// </summary>
    public decimal UsdPricePerCredit { get; set; } = 1m;
    public decimal MinCredits { get; set; } = 5m;
    public decimal MaxCredits { get; set; } = 200m;

    public bool IsConfigured =>
        Enabled &&
        IsLikelySecretKey(SecretKey) &&
        IsSupportedCurrency(Currency) &&
        PricePerCredit > 0 &&
        MinCredits > 0 &&
        MaxCredits >= MinCredits;

    public bool IsLiveMode
    {
        get
        {
            var key = SecretKey?.Trim() ?? "";
            return key.StartsWith("sk_live_", StringComparison.Ordinal) || key.StartsWith("rk_live_", StringComparison.Ordinal);
        }
    }

    public string NormalizedCurrency => NormalizeCurrency(Currency);

    public static string NormalizeCurrency(string? value) => (value ?? "").Trim().ToLowerInvariant();

    public static bool IsSupportedCurrency(string? value) => SupportedCurrencies.Contains(NormalizeCurrency(value));

    public static bool IsLikelySecretKey(string? value)
    {
        var key = value?.Trim() ?? "";
        return key.Length >= 20 &&
            (key.StartsWith("sk_", StringComparison.Ordinal) || key.StartsWith("rk_", StringComparison.Ordinal));
    }

    public static bool IsLikelyWebhookSecret(string? value)
    {
        var secret = value?.Trim() ?? "";
        return secret.Length >= 20 && secret.StartsWith("whsec_", StringComparison.Ordinal);
    }

    /// <summary>What the customer pays for this many credits, in the smallest unit of the currency (grosze, cents).</summary>
    public long AmountMinorFor(decimal credits) => AmountMinor(credits, PricePerCredit);

    /// <summary>Whether a customer can pay in the currency their app shows, apart from <see cref="Currency"/>.</summary>
    public bool OffersOtherCurrencies => UsdPricePerCredit > 0;

    /// <summary>
    /// The currency a top-up is charged in and the price of one credit in it. The main currency keeps its own price;
    /// another supported currency the customer asks for costs <see cref="UsdPricePerCredit"/> at the day's rate
    /// (rates from USD), rounded up to a cent. Anything else falls back to the main currency.
    /// </summary>
    public (string Currency, decimal PricePerCredit) ChargeFor(string? requestedCurrency, IReadOnlyDictionary<string, decimal> ratesFromUsd)
    {
        var requested = NormalizeCurrency(requestedCurrency);
        if (requested == NormalizedCurrency || !OffersOtherCurrencies || !IsSupportedCurrency(requested))
        {
            return (NormalizedCurrency, PricePerCredit);
        }

        var rate = requested == "usd" ? 1m : ratesFromUsd.TryGetValue(requested.ToUpperInvariant(), out var found) ? found : 0m;
        return rate > 0
            ? (requested, CreditPrice(UsdPricePerCredit, rate))
            : (NormalizedCurrency, PricePerCredit);
    }

    /// <summary>A dollar price in another currency, rounded up to a cent so the charge never falls under the dollar price.</summary>
    public static decimal CreditPrice(decimal usdPrice, decimal rateFromUsd) =>
        Math.Ceiling(usdPrice * rateFromUsd * 100m) / 100m;

    public static long AmountMinor(decimal credits, decimal pricePerCredit) =>
        decimal.ToInt64(decimal.Round(credits * pricePerCredit * 100m, 0, MidpointRounding.AwayFromZero));
}

/// <summary>
/// The shared mail service (mailer/ at the repo root). With no address or key, no mail is sent.
/// Key from config Mail:ProjectKey or the MAILER_KEY variable; address from Mail:ServiceUrl or MAILER_URL.
/// </summary>
public sealed class MailOptions
{
    public const string SectionName = "Mail";

    public string ServiceUrl { get; set; } = "";
    public string ProjectKey { get; set; } = "";

    public bool IsConfigured =>
        Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
        !string.IsNullOrWhiteSpace(ProjectKey);
}

/// <summary>
/// Price lists of the providers whose bills come as tokens or per-minute rates, in USD. Defaults: Gemini Live and
/// gpt-5.4-mini list prices (December 2026), ConversationRelay as Twilio bills it. Change them here when a price
/// or the model changes; each call keeps its token counts, so a figure can be worked out again.
/// </summary>
public sealed class AiModelPrice
{
    public decimal Input { get; set; }
    public decimal CachedInput { get; set; }
    public decimal Output { get; set; }
    /// <summary>False when the model is not in the list and the fallback prices were used.</summary>
    public bool Known { get; set; } = true;
}

public sealed class CostOptions
{
    public const string SectionName = "Costs";

    public decimal GeminiAudioInputPer1M { get; set; } = 3.00m;
    public decimal GeminiTextInputPer1M { get; set; } = 0.75m;
    public decimal GeminiAudioOutputPer1M { get; set; } = 12.00m;
    public decimal GeminiTextOutputPer1M { get; set; } = 4.50m;
    /// <summary>
    /// Google's per-minute equivalents for Live audio, used only for a Gemini call with no token record (calls from
    /// before tokens were recorded): a full minute heard and a full minute spoken, so an upper estimate.
    /// </summary>
    public decimal GeminiAudioInputPerMinute { get; set; } = 0.005m;
    public decimal GeminiAudioOutputPerMinute { get; set; } = 0.018m;

    /// <summary>
    /// Text models by id (the longest one the reported model starts with wins, so "gpt-6-luna" covers
    /// "gpt-6-luna-2026-11-20"). Prices per 1M tokens: input, cached input, output. Defaults: official list prices,
    /// December 2026. A model missing here falls back to the Ai*Per1M figures below.
    /// </summary>
    public Dictionary<string, AiModelPrice> AiModels { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gpt-6-luna"] = new() { Input = 0.10m, CachedInput = 0.01m, Output = 0.50m },
        ["gpt-5.4-mini"] = new() { Input = 0.75m, CachedInput = 0.075m, Output = 4.50m },
        ["gpt-5.4-nano"] = new() { Input = 0.20m, CachedInput = 0.02m, Output = 1.25m },
        ["claude-haiku-5-5"] = new() { Input = 0.10m, CachedInput = 0.01m, Output = 0.50m }
    };

    public decimal AiInputPer1M { get; set; } = 0.75m;
    public decimal AiCachedInputPer1M { get; set; } = 0.075m;
    public decimal AiOutputPer1M { get; set; } = 4.50m;

    public AiModelPrice PriceFor(string? model)
    {
        var id = (model ?? "").Trim();
        var match = AiModels
            .Where(item => id.StartsWith(item.Key, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.Key.Length)
            .Select(item => item.Value)
            .FirstOrDefault();
        return match ?? new AiModelPrice { Input = AiInputPer1M, CachedInput = AiCachedInputPer1M, Output = AiOutputPer1M, Known = false };
    }

    /// <summary>Twilio ConversationRelay per started minute (seen on the Twilio bill: 1 minute = $0.07).</summary>
    public decimal RelayPerMinute { get; set; } = 0.07m;
    /// <summary>Twilio Media Streams (the Gemini Live engine's audio): "calls-media-stream-minutes" on the bill, $0.004.</summary>
    public decimal MediaStreamPerMinute { get; set; } = 0.004m;
}
