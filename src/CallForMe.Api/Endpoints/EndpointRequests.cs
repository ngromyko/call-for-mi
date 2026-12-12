using CallForMe.Api.Options;
using System.Text.Json.Serialization;

public sealed record SendSecretDigitsRequest(string? Digits);
public sealed record PushSubscribeRequest(string? Endpoint, string? P256dh, string? Auth);
public sealed record PushUnsubscribeRequest(string? Endpoint);
public sealed record SaveOpenAiSettingsRequest(string ApiKey, string? Model, string? Provider = null);

public sealed record AdminLoginRequest(string Password);

public sealed record AuthRequest(string Username, string Password);

public sealed record TelegramLoginRequest(
    [property: JsonPropertyName("id_token")] string? IdToken,
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("first_name")] string? FirstName,
    [property: JsonPropertyName("last_name")] string? LastName,
    [property: JsonPropertyName("username")] string? Username,
    [property: JsonPropertyName("photo_url")] string? PhotoUrl,
    [property: JsonPropertyName("auth_date")] long AuthDate,
    [property: JsonPropertyName("hash")] string? Hash,
    // The phone way in: the code from Telegram's page, the PKCE verifier and the address it returned to.
    [property: JsonPropertyName("code")] string? Code = null,
    [property: JsonPropertyName("code_verifier")] string? CodeVerifier = null,
    [property: JsonPropertyName("redirect_uri")] string? RedirectUri = null);

public sealed record SaveTwilioSettingsRequest(
    string AccountSid,
    string AuthToken,
    string FromNumber,
    string PublicBaseUrl,
    string? ByocTrunkSid = null,
    string? ByocCountries = null,
    string? ByocFromNumber = null);

public sealed record SaveVoiceSettingsRequest(
    string? TtsProvider,
    string? Voice,
    List<VoiceChoice>? Voices);

public sealed record SaveUserVoiceRequest(string? Voice);

public sealed record SaveTonPaymentsSettingsRequest(
    string WalletAddress,
    decimal CreditsPerTon,
    decimal MinTonAmount);

public sealed record SaveUsdtPaymentsSettingsRequest(
    string WalletAddress,
    string Network,
    decimal CreditsPerUsdt,
    decimal MinUsdtAmount);

public sealed record SaveStripePaymentsSettingsRequest(
    string? SecretKey,
    string? WebhookSecret,
    string? Currency,
    decimal PricePerCredit,
    decimal MinCredits,
    decimal MaxCredits);

/// <param name="Currency">The currency the app shows prices in ("eur", "usd"...); an unsupported one means the main card currency.</param>
public sealed record CreateStripeCheckoutRequest(decimal Credits, string? Currency = null);

// Credential: an ID token from Google's own button. AccessToken: from our button, through Google's account chooser.
// Language: the site language at sign-in, for mail to this account (ru, uk, en, pl, es, de).
public sealed record GoogleLoginRequest(string? Credential, string? AccessToken = null, string? Language = null);

public sealed record SaveGoogleAuthRequest(string? ClientId);
// AccessToken: from Facebook Login (the JS SDK or the redirect back to /auth/facebook/callback).
public sealed record FacebookLoginRequest(string? AccessToken, string? Language = null);
// An empty AppSecret keeps the saved one; an empty AppId switches Facebook sign-in off.
public sealed record SaveFacebookAuthRequest(string? AppId, string? AppSecret);
// Each field left out (null) keeps what is saved; LoginSecret is the client secret of Telegram's web login.
public sealed record SaveTelegramBotRequest(string? BotToken, string? LoginSecret = null);
// Engine: "ConversationRelay" or "GeminiLive". An empty GeminiApiKey keeps the saved key.
// GeminiVoicesByLanguage: optional voice per language ("ru", "pl"…); null keeps the saved ones, an empty map clears them.
public sealed record SaveCallEngineRequest(
    string? Engine,
    string? GeminiApiKey,
    string? GeminiModel,
    string? GeminiVoice,
    Dictionary<string, string>? GeminiVoicesByLanguage = null);

// An empty token switches the server events off.
public sealed record SaveMetaConversionsRequest(string? AccessToken);
