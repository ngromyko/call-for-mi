using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.AspNetCore.DataProtection;
using CallForMe.Api.Endpoints;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

/// <summary>
/// The Telegram bot: people write to it in their own words ("call +48 … and book a table for Friday"),
/// an AI turns that into a call, and the bot reports back — the assistant's questions while the call runs
/// and the outcome when it is over. A Telegram user gets the same CallForMe account as signing in with
/// Telegram on the site, so balance and history are shared.
/// </summary>
public sealed class TelegramBotService : BackgroundService
{
    public const string WebhookPath = "/telegram/bot";
    public const string InternalKeyPrefix = "cfmbot_";
    private const int MaxTurns = 16;
    private static readonly TimeSpan ConversationLifetime = TimeSpan.FromHours(3);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IOptionsMonitor<TelegramAuthOptions> _telegram;
    private readonly IOptionsMonitor<AiOptions> _ai;
    private readonly IHttpClientFactory _clients;
    private readonly IServiceScopeFactory _scopes;
    private readonly SqliteDatabase _database;
    private readonly IConfiguration _configuration;
    private readonly ITimeLimitedDataProtector _protector;
    private readonly ILogger<TelegramBotService> _logger;
    private readonly ConcurrentDictionary<long, Conversation> _conversations = new();
    private string? _registeredFor;

    public TelegramBotService(
        IOptionsMonitor<TelegramAuthOptions> telegram,
        IOptionsMonitor<AiOptions> ai,
        IHttpClientFactory clients,
        IServiceScopeFactory scopes,
        SqliteDatabase database,
        IConfiguration configuration,
        IDataProtectionProvider dataProtection,
        PushService push,
        ILogger<TelegramBotService> logger)
    {
        _telegram = telegram;
        _ai = ai;
        _clients = clients;
        _scopes = scopes;
        _database = database;
        _configuration = configuration;
        _protector = dataProtection.CreateProtector("telegram-bot-api").ToTimeLimitedDataProtector();
        _logger = logger;
        push.Notified += OnCallNotification;
    }

    private string Token => (_telegram.CurrentValue.BotToken ?? "").Trim();

    public bool Enabled => Token.Length > 0;

    /// <summary>Telegram sends this value with every webhook call; it proves the call came from Telegram.</summary>
    public string WebhookSecret => SecretFor(Token);

    public static string SecretFor(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("callforme-webhook:" + token)))[..48];

    /// <summary>A two-minute key the bot uses to call this server's own API as the user.</summary>
    public string InternalKey(Guid userId) =>
        InternalKeyPrefix + _protector.Protect(userId.ToString("N"), TimeSpan.FromMinutes(2));

    public Guid? ReadInternalKey(string key)
    {
        if (!key.StartsWith(InternalKeyPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            return Guid.TryParseExact(_protector.Unprotect(key[InternalKeyPrefix.Length..]), "N", out var id) ? id : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    // Registers the webhook whenever a bot token appears or changes (it can be saved on the admin page).
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var token = Token;
                if (token.Length > 0 && _registeredFor != token)
                {
                    await RegisterAsync(stoppingToken);
                    _registeredFor = token;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "Telegram bot webhook could not be registered.");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }

    private async Task RegisterAsync(CancellationToken cancellationToken)
    {
        var site = (_configuration["PublicSiteUrl"] ?? Environment.GetEnvironmentVariable("PUBLIC_SITE_URL") ?? "https://callforme.xyz").TrimEnd('/');
        if (!site.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("Telegram bot webhook skipped: {Site} is not https.", site);
            return;
        }

        await BotAsync("setWebhook", new JsonObject
        {
            ["url"] = site + WebhookPath,
            ["secret_token"] = WebhookSecret,
            ["allowed_updates"] = new JsonArray("message"),
            ["drop_pending_updates"] = true
        }, cancellationToken);
        await BotAsync("setMyCommands", new JsonObject
        {
            ["commands"] = new JsonArray(
                new JsonObject { ["command"] = "start", ["description"] = "Что умеет бот / What the bot does" },
                new JsonObject { ["command"] = "balance", ["description"] = "Баланс / Balance" },
                new JsonObject { ["command"] = "new", ["description"] = "Начать заново / Start over" })
        }, cancellationToken);
        _logger.LogInformation("Telegram bot webhook registered at {Url}.", site + WebhookPath);
    }

    /// <summary>Takes one update from the webhook. Returns at once; the reply is worked out in the background.</summary>
    public void Accept(JsonNode? update, string loopbackUrl)
    {
        var message = update?["message"] as JsonObject;
        if (message?["chat"]?["type"]?.GetValue<string>() != "private" || message["from"] is not JsonObject from)
        {
            return;
        }

        var text = message["text"]?.GetValue<string>()?.Trim();
        var chatId = message["chat"]!["id"]!.GetValue<long>();
        if (string.IsNullOrEmpty(text))
        {
            _ = Task.Run(() => SendAsync(chatId, Texts(from).OnlyText));
            return;
        }

        _ = Task.Run(() => HandleSafelyAsync(chatId, from, text, loopbackUrl));
    }

    private async Task HandleSafelyAsync(long chatId, JsonObject from, string text, string loopbackUrl)
    {
        var conversation = _conversations.GetOrAdd(chatId, _ => new Conversation());
        // One message at a time per chat, so two quick messages cannot start two calls.
        await conversation.Lock.WaitAsync();
        try
        {
            await HandleAsync(chatId, from, text, loopbackUrl, conversation);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Telegram bot message failed.");
            await SendAsync(chatId, Texts(from).Failed);
        }
        finally
        {
            conversation.Lock.Release();
        }
    }

    private async Task HandleAsync(long chatId, JsonObject from, string text, string loopbackUrl, Conversation conversation)
    {
        var texts = Texts(from);
        using var scope = _scopes.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var (user, newAccount) = await users.GetOrCreateTelegramAsync(new TelegramUserProfile(
            from["id"]!.GetValue<long>(),
            from["username"]?.GetValue<string>(),
            from["first_name"]?.GetValue<string>(),
            from["last_name"]?.GetValue<string>(),
            null), CancellationToken.None);
        if (newAccount)
        {
            // An account first made by the bot gets the same free first call as one made by Telegram sign-in on the site.
            await AuthEndpoints.GiveWelcomeBonusAsync(
                scope.ServiceProvider.GetRequiredService<IBillingRepository>(),
                scope.ServiceProvider.GetRequiredService<FreeCalls>(),
                scope.ServiceProvider.GetRequiredService<IOptionsMonitor<WelcomeBonusOptions>>().CurrentValue,
                user,
                _logger,
                CancellationToken.None);
        }
        var api = new BotApi(this, user.Id, loopbackUrl);

        if (conversation.LastActivity < DateTimeOffset.UtcNow - ConversationLifetime)
        {
            conversation.Turns.Clear();
        }

        conversation.LastActivity = DateTimeOffset.UtcNow;
        conversation.UserLanguage = texts.Locale;

        var command = text.Split(' ', 2)[0].ToLowerInvariant();
        if (command is "/start" or "/help")
        {
            conversation.Turns.Clear();
            await SendAsync(chatId, texts.Welcome);
            return;
        }

        if (command == "/new")
        {
            conversation.Turns.Clear();
            await SendAsync(chatId, texts.StartOver);
            return;
        }

        var (balance, freeCallSeconds) = await api.BalanceAsync();
        if (command == "/balance")
        {
            await SendAsync(chatId, texts.Balance(balance));
            return;
        }

        if (!_ai.CurrentValue.IsConfigured)
        {
            await SendAsync(chatId, texts.Failed);
            return;
        }

        await BotAsync("sendChatAction", new JsonObject { ["chat_id"] = chatId, ["action"] = "typing" }, CancellationToken.None);
        conversation.Add("USER", text);
        var live = conversation.CallId is { } callId ? await api.GetCallAsync(callId) : null;
        if (live is not null && !IsLive(live))
        {
            live = null;
        }

        var ai = scope.ServiceProvider.GetRequiredService<AiConversationService>();
        var turn = await ai.BotTurnAsync(BotInstructions(texts.Locale), BotInput(conversation, balance, live, freeCallSeconds), CancellationToken.None);
        if (turn is null)
        {
            await SendAsync(chatId, texts.Failed);
            return;
        }

        var reply = turn.Reply?.Trim();
        switch (turn.Action)
        {
            case "create_call" when live is null && !string.IsNullOrWhiteSpace(turn.PhoneNumber) && !string.IsNullOrWhiteSpace(turn.Goal):
                var (created, error) = await api.CreateCallAsync(turn.PhoneNumber!, turn.Goal!, turn.CallLanguage, conversation.UserLanguage);
                if (created is not null)
                {
                    conversation.CallId = created;
                    reply = string.IsNullOrWhiteSpace(reply) ? texts.Calling : reply;
                    reply += "\n\n" + texts.WatchOnSite(SiteUrl() + "/?call=" + created);
                }
                else
                {
                    reply = texts.CallFailed(error);
                }

                break;
            case "answer_call" when live is not null && !string.IsNullOrWhiteSpace(turn.Message):
                var sent = await api.SendCallMessageAsync(conversation.CallId!.Value, turn.Message!);
                reply = sent ? (string.IsNullOrWhiteSpace(reply) ? texts.Passed : reply) : texts.Failed;
                break;
            case "end_call" when live is not null:
                await api.EndCallAsync(conversation.CallId!.Value);
                reply = string.IsNullOrWhiteSpace(reply) ? texts.Ending : reply;
                break;
        }

        if (string.IsNullOrWhiteSpace(reply))
        {
            reply = texts.Failed;
        }

        conversation.Add("BOT", reply);
        await SendAsync(chatId, reply);
    }

    private static string BotInstructions(string locale) => $"""
        You are the CallForMe Telegram bot. CallForMe makes phone calls for people: an AI assistant phones a business or office,
        speaks the callee's language (Polish, German, English, …) and pursues the user's goal, then reports the outcome.
        Users are mostly Russian- and Ukrainian-speaking people living in Europe. Reply in the user's language (their UI language is {locale});
        be short and friendly, plain text, no markdown.

        You decide one action per user message:
        - "none": just answer (explain, ask a clarifying question, or ask for confirmation).
        - "create_call": start the call. Only when you know BOTH the phone number and what to achieve, AND the user has confirmed
          your one-line summary of the call (number + goal) in their last message ("да", "так", "yes", "ok", "звони"…).
          Before that, restate the number and the goal and ask "Звоню?" (in the user's language) with action "none".
          If the user's first message already contains the number and a clear goal and explicitly says to call now, you may skip the confirmation.
          The goal must be written for the calling assistant in English or the user's language, with every detail the user gave
          (names, dates, times, booking numbers, what to ask, what is acceptable). Never invent details.
          Phone number: as given, best with the country code (+48 Poland, +49 Germany …). If the user gives no country code, keep it as typed.
          callLanguage: BCP-47 language of the people being called (e.g. pl-PL) or null to pick it from the number.
        - "answer_call": a call is live and the user's message is an answer or instruction for the assistant on the line; put it in "message".
        - "end_call": the user asks to hang up the live call.
        Calls are paid from the balance in US dollars (about {CallPricing.CreditsPerMinuteUsd} USD per minute to most countries). If the balance is below 1 USD, do not start a call: tell the user to top up on {SiteUrlStatic()} (Wallet).
        Secret codes (PIN, passwords) are never sent through the chat: the user enters them on the site.
        Do not promise what the assistant cannot do (it cannot send documents, pay, or visit places).
        """;

    private static string BotInput(Conversation conversation, decimal? balance, JsonObject? live, int freeCallSeconds = 0)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"Balance: {(balance is null ? "unknown" : balance.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))} USD.");
        if (freeCallSeconds > 0)
        {
            // The free first call needs no balance: without this line the rule about topping up would refuse it.
            builder.AppendLine($"The user's first call is free for its first {freeCallSeconds / 60} minutes, to any country: start it whatever the balance is, and do not ask them to top up first.");
        }
        if (live is null)
        {
            builder.AppendLine("No call is live right now.");
        }
        else
        {
            builder.AppendLine($"A call is live: number {live["phoneNumber"]}, status {live["status"]}, goal: {live["prompt"]}");
            if (live["pendingQuestion"]?.GetValue<string>() is { Length: > 0 } question)
            {
                builder.AppendLine($"The assistant on the line is waiting for the user's answer to: {question}");
            }
        }

        builder.AppendLine();
        builder.AppendLine("Conversation so far (oldest first):");
        foreach (var (who, text) in conversation.Turns)
        {
            builder.AppendLine($"{who}: {text}");
        }

        return builder.ToString();
    }

    private static bool IsLive(JsonObject call) =>
        call["status"]?.GetValue<string>() is "Created" or "Queued" or "Calling" or "Ringing" or "InProgress"
            or "created" or "queued" or "calling" or "ringing" or "inProgress";

    // Questions from the assistant and the outcome of a call also go to the user's Telegram chat.
    // Telegram delivers them only to people who have started the bot, so others are skipped silently.
    private void OnCallNotification(CallSession call, string body)
    {
        if (!Enabled || call.UserId is not { } userId)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                if (TelegramIdOf(userId) is not { } chatId)
                {
                    return;
                }

                var title = string.IsNullOrWhiteSpace(call.DisplayName) ? call.PhoneNumber : call.DisplayName;
                var conversation = _conversations.GetOrAdd(chatId, _ => new Conversation());
                var text = $"📞 {title}\n{body}";
                conversation.Add("BOT", text);
                await SendAsync(chatId, text, quiet: true);
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "Telegram notification was not delivered.");
            }
        });
    }

    private long? TelegramIdOf(Guid userId)
    {
        using var connection = _database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT telegram_id FROM users WHERE id = $id";
        command.Parameters.AddWithValue("$id", userId.ToString());
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : long.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture), out var id) ? id : null;
    }

    private async Task SendAsync(long chatId, string text, bool quiet = false)
    {
        try
        {
            await BotAsync("sendMessage", new JsonObject
            {
                ["chat_id"] = chatId,
                ["text"] = text.Length > 4000 ? text[..4000] + "…" : text,
                ["disable_web_page_preview"] = true,
                ["disable_notification"] = false
            }, CancellationToken.None, quiet);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Telegram message was not sent.");
        }
    }

    private async Task BotAsync(string method, JsonObject body, CancellationToken cancellationToken, bool quiet = false)
    {
        using var client = _clients.CreateClient(nameof(TelegramBotService));
        using var response = await client.PostAsync(
            $"https://api.telegram.org/bot{Token}/{method}",
            new StringContent(body.ToJsonString(Json), Encoding.UTF8, "application/json"),
            cancellationToken);
        if (!response.IsSuccessStatusCode && !quiet)
        {
            // The token is part of the URL, so only the method and the answer are logged.
            _logger.LogWarning("Telegram {Method} failed: {Status} {Body}", method, (int)response.StatusCode,
                await response.Content.ReadAsStringAsync(cancellationToken));
        }
    }

    private string SiteUrl() => (_configuration["PublicSiteUrl"] ?? SiteUrlStatic()).TrimEnd('/');

    private static string SiteUrlStatic() => (Environment.GetEnvironmentVariable("PUBLIC_SITE_URL") ?? "https://callforme.xyz").TrimEnd('/');

    private static BotTexts Texts(JsonObject from)
    {
        var language = from["language_code"]?.GetValue<string>()?.ToLowerInvariant() ?? "";
        return language.StartsWith("uk") ? BotTexts.Ukrainian
            : language.StartsWith("ru") || language.StartsWith("be") || language.StartsWith("kk") ? BotTexts.Russian
            : language.StartsWith("pl") ? BotTexts.Polish
            : BotTexts.English;
    }

    private sealed class Conversation
    {
        public SemaphoreSlim Lock { get; } = new(1, 1);
        public List<(string Who, string Text)> Turns { get; } = [];
        public DateTimeOffset LastActivity { get; set; } = DateTimeOffset.UtcNow;
        public Guid? CallId { get; set; }
        public string UserLanguage { get; set; } = "ru-RU";

        public void Add(string who, string text)
        {
            lock (Turns)
            {
                Turns.Add((who, text.Length > 1500 ? text[..1500] : text));
                if (Turns.Count > MaxTurns)
                {
                    Turns.RemoveRange(0, Turns.Count - MaxTurns);
                }
            }
        }
    }

    /// <summary>This server's own HTTP API, called as the user (the same path the site and AI assistants use).</summary>
    private sealed class BotApi(TelegramBotService bot, Guid userId, string baseUrl)
    {
        public async Task<(decimal? Balance, int FreeCallSeconds)> BalanceAsync()
        {
            var (ok, body) = await SendAsync(HttpMethod.Get, $"/api/balance/user-{userId:N}", null);
            decimal? balance = ok && body?["balance"] is JsonValue value && value.TryGetValue<decimal>(out var credits) ? credits : null;
            var freeSeconds = ok && body?["freeCallSeconds"] is JsonValue free && free.TryGetValue<int>(out var seconds) ? seconds : 0;
            return (balance, freeSeconds);
        }

        public async Task<JsonObject?> GetCallAsync(Guid callId)
        {
            var (ok, body) = await SendAsync(HttpMethod.Get, $"/api/calls/{callId}", null);
            return ok ? body as JsonObject : null;
        }

        public async Task<(Guid? Id, string? Error)> CreateCallAsync(string phoneNumber, string goal, string? language, string userLanguage)
        {
            var (ok, body) = await SendAsync(HttpMethod.Post, "/api/calls", new JsonObject
            {
                ["phoneNumber"] = phoneNumber,
                ["prompt"] = goal,
                ["userLanguage"] = userLanguage,
                ["language"] = string.IsNullOrWhiteSpace(language) ? "auto" : language,
                ["autoPilot"] = true,
                ["recordingConsentConfirmed"] = false
            });
            if (ok && body?["id"]?.GetValue<string>() is { } id && Guid.TryParse(id, out var callId))
            {
                return (callId, null);
            }

            var reason = body?["detail"]?.GetValue<string>()
                ?? (body?["errors"] as JsonObject)?.Select(pair => pair.Value?[0]?.GetValue<string>()).FirstOrDefault(item => item is not null)
                ?? body?["title"]?.GetValue<string>();
            return (null, reason);
        }

        public async Task<bool> SendCallMessageAsync(Guid callId, string text) =>
            (await SendAsync(HttpMethod.Post, $"/api/calls/{callId}/messages", new JsonObject { ["text"] = text })).Ok;

        public async Task EndCallAsync(Guid callId) =>
            await SendAsync(HttpMethod.Post, $"/api/calls/{callId}/end", new JsonObject());

        private async Task<(bool Ok, JsonNode? Body)> SendAsync(HttpMethod method, string path, JsonObject? body)
        {
            using var request = new HttpRequestMessage(method, baseUrl + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bot.InternalKey(userId));
            if (body is not null)
            {
                request.Content = new StringContent(body.ToJsonString(Json), Encoding.UTF8, "application/json");
            }

            using var client = bot._clients.CreateClient();
            using var response = await client.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            JsonNode? node = null;
            try
            {
                node = string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
            }
            catch (JsonException)
            {
            }

            return (response.IsSuccessStatusCode, node);
        }
    }
}

public sealed record BotTexts(
    string Locale,
    string Welcome,
    string StartOver,
    string OnlyText,
    string Failed,
    string Calling,
    string Passed,
    string Ending,
    Func<decimal?, string> Balance,
    Func<string?, string> CallFailed,
    Func<string, string> WatchOnSite)
{
    public static readonly BotTexts Russian = new(
        "ru-RU",
        "Привет! Я CallForMe — ИИ, который звонит за вас.\n\nНапишите, куда позвонить и что нужно, например:\n«Позвони в клинику +48 22 123 45 67, запиши меня к терапевту на пятницу после 15:00, имя Анна Ковальчук».\n\nЯ уточню детали, позвоню на нужном языке и пришлю итог. Баланс: /balance",
        "Хорошо, начнём заново. Куда позвонить?",
        "Пока я понимаю только текст. Напишите, куда позвонить и что нужно.",
        "Не получилось, попробуйте ещё раз чуть позже.",
        "Звоню!",
        "Передал ассистенту.",
        "Кладу трубку.",
        balance => balance is null ? "Не удалось узнать баланс." : $"Баланс: ${balance:0.00} (≈ {Math.Floor(balance.Value / CallPricing.CreditsPerMinuteUsd)} мин разговора). Пополнить: callforme.xyz → Кошелёк",
        error => "Не удалось начать звонок" + (string.IsNullOrWhiteSpace(error) ? "." : $": {error}"),
        url => $"Следить за разговором вживую: {url}");

    public static readonly BotTexts Ukrainian = Russian with
    {
        Locale = "uk-UA",
        Welcome = "Привіт! Я CallForMe — ШІ, який телефонує за вас.\n\nНапишіть, куди зателефонувати і що потрібно, наприклад:\n«Подзвони в клініку +48 22 123 45 67, запиши мене до терапевта на п'ятницю після 15:00, ім'я Анна Ковальчук».\n\nЯ уточню деталі, подзвоню потрібною мовою і надішлю підсумок. Баланс: /balance",
        StartOver = "Добре, почнемо спочатку. Куди зателефонувати?",
        OnlyText = "Поки я розумію лише текст. Напишіть, куди зателефонувати і що потрібно.",
        Failed = "Не вийшло, спробуйте ще раз трохи пізніше.",
        Calling = "Телефоную!",
        Passed = "Передав асистенту.",
        Ending = "Кладу слухавку.",
        Balance = balance => balance is null ? "Не вдалося дізнатися баланс." : $"Баланс: ${balance:0.00} (≈ {Math.Floor(balance.Value / CallPricing.CreditsPerMinuteUsd)} хв розмови). Поповнити: callforme.xyz → Гаманець",
        CallFailed = error => "Не вдалося почати дзвінок" + (string.IsNullOrWhiteSpace(error) ? "." : $": {error}"),
        WatchOnSite = url => $"Стежити за розмовою наживо: {url}"
    };

    public static readonly BotTexts English = Russian with
    {
        Locale = "en-US",
        Welcome = "Hi! I'm CallForMe — an AI that makes phone calls for you.\n\nTell me where to call and what you need, for example:\n\"Call the clinic +48 22 123 45 67 and book me with a GP on Friday after 3 pm, name Anna Kowalczuk.\"\n\nI'll check the details, call in the right language and send you the outcome. Balance: /balance",
        StartOver = "OK, let's start over. Where should I call?",
        OnlyText = "For now I only understand text. Tell me where to call and what you need.",
        Failed = "That didn't work, please try again a bit later.",
        Calling = "Calling!",
        Passed = "Passed it on to the assistant.",
        Ending = "Hanging up.",
        Balance = balance => balance is null ? "Couldn't get your balance." : $"Balance: ${balance:0.00} (≈ {Math.Floor(balance.Value / CallPricing.CreditsPerMinuteUsd)} min of calls). Top up: callforme.xyz → Wallet",
        CallFailed = error => "Couldn't start the call" + (string.IsNullOrWhiteSpace(error) ? "." : $": {error}"),
        WatchOnSite = url => $"Follow the call live: {url}"
    };

    public static readonly BotTexts Polish = English with
    {
        Locale = "pl-PL",
        Welcome = "Cześć! Jestem CallForMe — AI, które dzwoni za Ciebie.\n\nNapisz, gdzie zadzwonić i czego potrzebujesz, np.:\n„Zadzwoń do przychodni +48 22 123 45 67 i umów mnie do internisty na piątek po 15:00, Anna Kowalczuk”.\n\nDopytam o szczegóły, zadzwonię w odpowiednim języku i wyślę wynik. Saldo: /balance",
        StartOver = "Dobrze, zacznijmy od nowa. Gdzie zadzwonić?",
        OnlyText = "Na razie rozumiem tylko tekst. Napisz, gdzie zadzwonić i czego potrzebujesz.",
        Failed = "Nie udało się, spróbuj ponownie za chwilę.",
        Calling = "Dzwonię!",
        Passed = "Przekazałem asystentowi.",
        Ending = "Rozłączam.",
        Balance = balance => balance is null ? "Nie udało się sprawdzić salda." : $"Saldo: ${balance:0.00} (≈ {Math.Floor(balance.Value / CallPricing.CreditsPerMinuteUsd)} min rozmów). Doładuj: callforme.xyz → Portfel",
        CallFailed = error => "Nie udało się rozpocząć połączenia" + (string.IsNullOrWhiteSpace(error) ? "." : $": {error}"),
        WatchOnSite = url => $"Śledź rozmowę na żywo: {url}"
    };
}
