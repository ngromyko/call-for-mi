using System.Text.Json;
using System.Text.Json.Nodes;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public sealed class LocalSettingsWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly IOptionsMonitor<AiOptions> _aiOptions;
    private readonly IOptionsMonitor<TwilioOptions> _twilioOptions;
    private readonly IOptionsMonitor<TonPaymentsOptions> _tonOptions;
    private readonly IOptionsMonitor<UsdtPaymentsOptions> _usdtOptions;
    private readonly IOptionsMonitor<StripePaymentsOptions> _stripeOptions;
    private readonly IConfiguration _configuration;

    public LocalSettingsWriter(
        IHostEnvironment environment,
        IOptionsMonitor<AiOptions> aiOptions,
        IOptionsMonitor<TwilioOptions> twilioOptions,
        IOptionsMonitor<TonPaymentsOptions> tonOptions,
        IOptionsMonitor<UsdtPaymentsOptions> usdtOptions,
        IOptionsMonitor<StripePaymentsOptions> stripeOptions,
        IConfiguration configuration)
    {
        _path = Path.Combine(environment.ContentRootPath, "appsettings.Local.json");
        _aiOptions = aiOptions;
        _twilioOptions = twilioOptions;
        _tonOptions = tonOptions;
        _usdtOptions = usdtOptions;
        _stripeOptions = stripeOptions;
        _configuration = configuration;
    }

    public async Task SaveAiAsync(string provider, string apiKey, string? model, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        var current = _aiOptions.CurrentValue;
        var sameProvider = string.Equals(current.Provider, provider, StringComparison.OrdinalIgnoreCase);
        var ai = GetSection(root, AiOptions.SectionName);
        ai["Enabled"] = true;
        ai["Provider"] = provider;
        ai["ApiKey"] = apiKey;
        // A model or endpoint of the other provider would not work, so they are only kept within one provider.
        ai["Model"] = !string.IsNullOrWhiteSpace(model)
            ? model
            : sameProvider ? current.Model : "";
        ai["BaseUrl"] = sameProvider ? current.BaseUrl : "";
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveTwilioAsync(
        string accountSid,
        string authToken,
        string fromNumber,
        string publicBaseUrl,
        CancellationToken cancellationToken,
        string? byocTrunkSid = null,
        string? byocCountries = null,
        string? byocFromNumber = null)
    {
        var root = await LoadAsync(cancellationToken);
        var current = _twilioOptions.CurrentValue;
        var credentialsChanged =
            !string.Equals(accountSid, current.AccountSid, StringComparison.Ordinal) ||
            !string.Equals(authToken, current.AuthToken, StringComparison.Ordinal);
        var twilio = GetSection(root, TwilioOptions.SectionName);
        twilio["Enabled"] = true;
        twilio["AccountSid"] = accountSid;
        twilio["AuthToken"] = authToken;
        twilio["FromNumber"] = fromNumber;
        twilio["PublicBaseUrl"] = publicBaseUrl;
        twilio["ByocTrunkSid"] = byocTrunkSid ?? current.ByocTrunkSid;
        twilio["ByocCountries"] = byocCountries ?? current.ByocCountries;
        twilio["ByocFromNumber"] = byocFromNumber ?? current.ByocFromNumber;
        twilio["ValidateSignatures"] = current.ValidateSignatures;
        if (credentialsChanged)
        {
            twilio["CredentialsValid"] = null;
            twilio["CredentialsError"] = null;
            twilio["CredentialsCheckedAt"] = null;
        }
        await SaveAsync(root, cancellationToken);
    }

    /// <summary>Stores the API key the server created for trial calls into the browser.</summary>
    public async Task SaveTwilioApiKeyAsync(string keySid, string keySecret, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        var twilio = GetSection(root, TwilioOptions.SectionName);
        twilio["ApiKeySid"] = keySid;
        twilio["ApiKeySecret"] = keySecret;
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveGoogleAuthAsync(string clientId, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        GetSection(root, GoogleAuthOptions.SectionName)["ClientId"] = clientId;
        await SaveAsync(root, cancellationToken);
    }

    /// <summary>An empty App ID switches Facebook sign-in off; a null secret keeps the saved one.</summary>
    public async Task SaveFacebookAuthAsync(string appId, string? appSecret, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        var facebook = GetSection(root, FacebookAuthOptions.SectionName);
        facebook["AppId"] = appId;
        if (appSecret is not null)
        {
            facebook["AppSecret"] = appSecret;
        }
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveMetaConversionsTokenAsync(string accessToken, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        GetSection(root, MetaConversionsOptions.SectionName)["AccessToken"] = accessToken;
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveTelegramLoginSecretAsync(string clientSecret, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        GetSection(root, TelegramAuthOptions.SectionName)["ClientSecret"] = clientSecret;
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveTelegramBotTokenAsync(string botToken, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        GetSection(root, TelegramAuthOptions.SectionName)["BotToken"] = botToken;
        await SaveAsync(root, cancellationToken);
    }

    /// <summary>
    /// Saves the call engine and the Gemini Live settings. An empty key keeps the saved one, so the admin
    /// can switch engines or change the model without typing the key again.
    /// </summary>
    public async Task SaveCallEngineAsync(
        string engine,
        string? geminiApiKey,
        string? geminiModel,
        string? geminiVoice,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? geminiVoicesByLanguage = null)
    {
        var root = await LoadAsync(cancellationToken);
        GetSection(root, CallEngineOptions.SectionName)["Engine"] = CallEngineOptions.Normalize(engine);
        var gemini = GetSection(root, GeminiLiveOptions.SectionName);
        if (!string.IsNullOrWhiteSpace(geminiApiKey))
        {
            gemini["ApiKey"] = geminiApiKey.Trim();
        }

        if (geminiModel is not null)
        {
            gemini["Model"] = string.IsNullOrWhiteSpace(geminiModel) ? GeminiLiveOptions.DefaultModel : geminiModel.Trim();
        }

        if (geminiVoice is not null)
        {
            gemini["Voice"] = geminiVoice.Trim();
        }

        if (geminiVoicesByLanguage is not null)
        {
            var voices = new System.Text.Json.Nodes.JsonObject();
            foreach (var (language, voice) in geminiVoicesByLanguage)
            {
                voices[language] = voice;
            }

            gemini["VoicesByLanguage"] = voices;
        }

        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveVoiceAsync(string ttsProvider, string voice, IReadOnlyList<VoiceChoice> voices, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        var twilio = GetSection(root, TwilioOptions.SectionName);
        twilio["TtsProvider"] = ttsProvider;
        twilio["Voice"] = voice;
        twilio["Voices"] = new JsonArray(voices
            .Select(item => (JsonNode)new JsonObject { ["Name"] = item.Name, ["Id"] = item.Id })
            .ToArray());
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveTwilioCredentialCheckAsync(
        bool isValid,
        string? error,
        CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        var twilio = GetSection(root, TwilioOptions.SectionName);
        twilio["CredentialsValid"] = isValid;
        twilio["CredentialsError"] = string.IsNullOrWhiteSpace(error) ? null : error;
        twilio["CredentialsCheckedAt"] = DateTimeOffset.UtcNow;
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveTonPaymentsAsync(
        string walletAddress,
        decimal creditsPerTon,
        decimal minTonAmount,
        CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        var current = _tonOptions.CurrentValue;
        var ton = GetSection(root, TonPaymentsOptions.SectionName);
        ton["Enabled"] = true;
        ton["WalletAddress"] = walletAddress;
        ton["CreditsPerTon"] = creditsPerTon > 0 ? creditsPerTon : current.CreditsPerTon;
        ton["MinTonAmount"] = minTonAmount > 0 ? minTonAmount : current.MinTonAmount;
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveUsdtPaymentsAsync(
        string walletAddress,
        string network,
        decimal creditsPerUsdt,
        decimal minUsdtAmount,
        CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        var current = _usdtOptions.CurrentValue;
        var usdt = GetSection(root, UsdtPaymentsOptions.SectionName);
        usdt["Enabled"] = true;
        usdt["WalletAddress"] = walletAddress;
        usdt["Network"] = string.IsNullOrWhiteSpace(network) ? current.Network : network.Trim();
        usdt["CreditsPerUsdt"] = creditsPerUsdt > 0 ? creditsPerUsdt : current.CreditsPerUsdt;
        usdt["MinUsdtAmount"] = minUsdtAmount > 0 ? minUsdtAmount : current.MinUsdtAmount;
        await SaveAsync(root, cancellationToken);
    }

    public async Task SaveStripePaymentsAsync(
        string secretKey,
        string webhookSecret,
        string currency,
        decimal pricePerCredit,
        decimal minCredits,
        decimal maxCredits,
        CancellationToken cancellationToken)
    {
        var root = await LoadAsync(cancellationToken);
        var current = _stripeOptions.CurrentValue;
        var stripe = GetSection(root, StripePaymentsOptions.SectionName);
        stripe["Enabled"] = true;
        stripe["SecretKey"] = secretKey;
        stripe["WebhookSecret"] = webhookSecret;
        stripe["Currency"] = string.IsNullOrWhiteSpace(currency) ? current.Currency : currency;
        stripe["PricePerCredit"] = pricePerCredit > 0 ? pricePerCredit : current.PricePerCredit;
        stripe["MinCredits"] = minCredits > 0 ? minCredits : current.MinCredits;
        stripe["MaxCredits"] = maxCredits > 0 ? maxCredits : current.MaxCredits;
        await SaveAsync(root, cancellationToken);
    }

    private async Task<JsonObject> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return new JsonObject();
        }

        await using var stream = File.OpenRead(_path);
        var node = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken);
        return node as JsonObject ?? new JsonObject();
    }

    private async Task SaveAsync(JsonObject root, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        await File.WriteAllTextAsync(_path, root.ToJsonString(JsonOptions), cancellationToken);
        // The file watcher picks the change up only a moment later; the page reads the settings right away.
        (_configuration as IConfigurationRoot)?.Reload();
    }

    private static JsonObject GetSection(JsonObject root, string name)
    {
        if (root[name] is JsonObject section)
        {
            return section;
        }

        section = new JsonObject();
        root[name] = section;
        return section;
    }
}
