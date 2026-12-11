using CallForMe.Api.Options;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public sealed class SqliteDatabase
{
    private readonly string _connectionString;

    public SqliteDatabase(IOptions<StorageOptions> options, IHostEnvironment environment)
    {
        var databasePath = string.IsNullOrWhiteSpace(options.Value.DatabasePath)
            ? "data/callforme.db"
            : options.Value.DatabasePath;
        var path = Path.IsPathRooted(databasePath)
            ? databasePath
            : Path.Combine(environment.ContentRootPath, databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Pooling = true
        }.ToString();
        Initialize();
    }

    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        // WAL is a property of the database file (set once in Initialize); these are per connection.
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000; PRAGMA synchronous = NORMAL;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private void Initialize()
    {
        using var connection = OpenConnection();
        using (var wal = connection.CreateCommand())
        {
            wal.CommandText = "PRAGMA journal_mode = WAL;";
            wal.ExecuteNonQuery();
        }

        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS calls (
                id TEXT PRIMARY KEY,
                user_id TEXT NULL,
                display_name TEXT NULL,
                phone_number TEXT NOT NULL,
                prompt TEXT NOT NULL,
                language TEXT NOT NULL,
                user_language TEXT NOT NULL,
                auto_pilot INTEGER NOT NULL,
                recording_consent_confirmed INTEGER NOT NULL,
                hidden INTEGER NOT NULL,
                twilio_call_sid TEXT NULL,
                status TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                ringing_at TEXT NULL,
                answered_at TEXT NULL,
                completed_at TEXT NULL,
                duration_seconds INTEGER NULL,
                billed_seconds INTEGER NULL,
                estimated_customer_cost TEXT NULL,
                estimated_provider_cost TEXT NULL,
                estimated_margin TEXT NULL,
                twilio_voice_actual_cost TEXT NULL,
                final_provider_cost TEXT NULL,
                final_margin TEXT NULL,
                pricing_tier TEXT NULL,
                billing_json TEXT NULL,
                usage_json TEXT NULL,
                error TEXT NULL,
                summary_json TEXT NULL,
                transcript_json TEXT NOT NULL,
                suggestions_json TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS users (
                id TEXT PRIMARY KEY,
                username TEXT NOT NULL UNIQUE,
                display_name TEXT NULL,
                password_hash TEXT NOT NULL,
                password_salt TEXT NOT NULL,
                telegram_id TEXT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS api_keys (
                user_id TEXT PRIMARY KEY,
                key_hash TEXT NOT NULL UNIQUE,
                hint TEXT NOT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS promo_codes (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                amount TEXT NOT NULL,
                max_redemptions INTEGER NULL,
                active INTEGER NOT NULL,
                expires_at TEXT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS client_balances (
                client_id TEXT PRIMARY KEY,
                balance TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS promo_redemptions (
                id TEXT PRIMARY KEY,
                promo_code_id TEXT NOT NULL,
                code TEXT NOT NULL,
                client_id TEXT NOT NULL,
                amount TEXT NOT NULL,
                created_at TEXT NOT NULL,
                UNIQUE(promo_code_id, client_id),
                FOREIGN KEY(promo_code_id) REFERENCES promo_codes(id)
            );

            CREATE TABLE IF NOT EXISTS ton_payments (
                id TEXT PRIMARY KEY,
                client_id TEXT NOT NULL,
                external_id TEXT NOT NULL UNIQUE,
                comment TEXT NOT NULL,
                wallet_address TEXT NOT NULL,
                sender_address TEXT NULL,
                asset_currency TEXT NULL,
                payment_link TEXT NULL,
                ton_amount TEXT NOT NULL,
                credits_amount TEXT NOT NULL,
                status TEXT NULL,
                created_at TEXT NOT NULL,
                received_at TEXT NOT NULL,
                submitted_at TEXT NULL,
                confirmed_at TEXT NULL,
                confirmed_by TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS push_subscriptions (
                endpoint TEXT PRIMARY KEY,
                user_id TEXT NOT NULL,
                p256dh TEXT NOT NULL,
                auth TEXT NOT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS user_avatars (
                user_id TEXT PRIMARY KEY,
                content_type TEXT NOT NULL,
                data BLOB NOT NULL,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS app_settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS meta_visitors (
                user_id TEXT PRIMARY KEY,
                fbc TEXT NULL,
                fbp TEXT NULL,
                ip TEXT NULL,
                user_agent TEXT NULL,
                source_url TEXT NULL,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS stripe_payments (
                id TEXT PRIMARY KEY,
                client_id TEXT NOT NULL,
                reference TEXT NOT NULL UNIQUE,
                session_id TEXT NOT NULL UNIQUE,
                currency TEXT NOT NULL,
                amount_minor INTEGER NOT NULL,
                credits_amount TEXT NOT NULL,
                status TEXT NOT NULL,
                created_at TEXT NOT NULL,
                confirmed_at TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS visit_steps (
                day TEXT NOT NULL,
                step TEXT NOT NULL,
                source TEXT NOT NULL,
                count INTEGER NOT NULL,
                PRIMARY KEY (day, step, source)
            );

            CREATE TABLE IF NOT EXISTS partners (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                code TEXT NOT NULL UNIQUE,
                token TEXT NOT NULL UNIQUE,
                percent TEXT NOT NULL,
                active INTEGER NOT NULL,
                created_at TEXT NOT NULL
            );

            -- What one call cost us, item by item: the Twilio line, ConversationRelay, Gemini, OpenAI/Claude.
            -- source: 'actual' (the provider's own figure), 'tokens' (counted tokens at the price list), 'tariff' (a rate).
            CREATE TABLE IF NOT EXISTS call_costs (
                call_id TEXT NOT NULL,
                component TEXT NOT NULL,
                amount REAL NOT NULL,
                source TEXT NOT NULL,
                input_tokens INTEGER NOT NULL DEFAULT 0,
                cached_tokens INTEGER NOT NULL DEFAULT 0,
                output_tokens INTEGER NOT NULL DEFAULT 0,
                detail TEXT NULL,
                updated_at TEXT NOT NULL,
                PRIMARY KEY (call_id, component)
            );

            -- What a provider billed us per day and category (Twilio usage records): the ground truth to check against.
            CREATE TABLE IF NOT EXISTS provider_daily_costs (
                provider TEXT NOT NULL,
                day TEXT NOT NULL,
                category TEXT NOT NULL,
                usage REAL NOT NULL,
                usage_unit TEXT NULL,
                amount REAL NOT NULL,
                updated_at TEXT NOT NULL,
                PRIMARY KEY (provider, day, category)
            );

            -- OAuth for AI assistants (Claude, ChatGPT) connecting to /mcp, next to the connection keys.
            -- Clients registered by DCR, and Client ID Metadata Documents (client_id is an https URL) fetched and kept a while.
            CREATE TABLE IF NOT EXISTS oauth_clients (
                client_id TEXT PRIMARY KEY,
                client_name TEXT NOT NULL,
                redirect_uris_json TEXT NOT NULL,
                source TEXT NOT NULL,
                created_at TEXT NOT NULL,
                fetched_at TEXT NULL
            );

            -- One sign-in in progress: made by /oauth/authorize, answered on the consent page (user_id and code_hash
            -- appear on Allow), gone when the code is traded for tokens or the row expires.
            CREATE TABLE IF NOT EXISTS oauth_requests (
                id TEXT PRIMARY KEY,
                client_id TEXT NOT NULL,
                redirect_uri TEXT NOT NULL,
                code_challenge TEXT NOT NULL,
                scope TEXT NOT NULL,
                state TEXT NULL,
                resource TEXT NOT NULL,
                user_id TEXT NULL,
                code_hash TEXT NULL UNIQUE,
                created_at TEXT NOT NULL,
                expires_at TEXT NOT NULL
            );

            -- A connected app: one per Allow. Tokens are stored as SHA-256 hashes; a refresh swaps both.
            CREATE TABLE IF NOT EXISTS oauth_grants (
                id TEXT PRIMARY KEY,
                user_id TEXT NOT NULL,
                client_id TEXT NOT NULL,
                client_name TEXT NOT NULL,
                redirect_host TEXT NOT NULL,
                scope TEXT NOT NULL,
                resource TEXT NOT NULL,
                access_hash TEXT NOT NULL UNIQUE,
                access_expires_at TEXT NOT NULL,
                refresh_hash TEXT NOT NULL UNIQUE,
                previous_refresh_hash TEXT NULL,
                refresh_expires_at TEXT NOT NULL,
                created_at TEXT NOT NULL,
                last_used_at TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS partner_payouts (
                id TEXT PRIMARY KEY,
                partner_id TEXT NOT NULL,
                amount TEXT NOT NULL,
                note TEXT NULL,
                created_at TEXT NOT NULL,
                FOREIGN KEY(partner_id) REFERENCES partners(id)
            );
            """;
        command.ExecuteNonQuery();
        AddColumnIfMissing(connection, "calls", "user_id", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "named_by_user", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, "calls", "language_by_user", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, "calls", "ringing_at", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "answered_at", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "completed_at", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "prepaid_refunded_at", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "seconds_settled_at", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "test_mode", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "engine", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "max_minutes", "INTEGER NULL");
        AddColumnIfMissing(connection, "calls", "max_hold_minutes", "INTEGER NULL");
        AddColumnIfMissing(connection, "calls", "voicemail", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "billed_seconds", "INTEGER NULL");
        AddColumnIfMissing(connection, "calls", "estimated_customer_cost", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "estimated_provider_cost", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "estimated_margin", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "twilio_voice_actual_cost", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "final_provider_cost", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "final_margin", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "pricing_tier", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "billing_json", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "usage_json", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "agent_json", "TEXT NULL");
        AddColumnIfMissing(connection, "ton_payments", "external_id", "TEXT NULL");
        AddColumnIfMissing(connection, "ton_payments", "sender_address", "TEXT NULL");
        AddColumnIfMissing(connection, "ton_payments", "asset_currency", "TEXT NULL");
        AddColumnIfMissing(connection, "ton_payments", "status", "TEXT NULL");
        AddColumnIfMissing(connection, "ton_payments", "received_at", "TEXT NULL");
        AddColumnIfMissing(connection, "ton_payments", "submitted_at", "TEXT NULL");
        AddColumnIfMissing(connection, "ton_payments", "confirmed_at", "TEXT NULL");
        AddColumnIfMissing(connection, "ton_payments", "confirmed_by", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "telegram_id", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "display_name", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "voice", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "google_id", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "facebook_id", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "referral_code", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "referred_by", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "referral_rewarded_at", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "context", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "email", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "language", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "welcome_email_sent_at", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "partner_id", "TEXT NULL");
        // Stripe's own fee for a card payment, in USD (worked out from Stripe's balance transaction).
        AddColumnIfMissing(connection, "stripe_payments", "fee_usd", "TEXT NULL");
        AddColumnIfMissing(connection, "stripe_payments", "payment_intent_id", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "partner_joined_at", "TEXT NULL");
        // The free first call (see FreeCalls): seconds granted at sign-up, the call holding it, and when that call was answered.
        AddColumnIfMissing(connection, "users", "free_call_seconds", "INTEGER NULL");
        AddColumnIfMissing(connection, "users", "free_call_id", "TEXT NULL");
        AddColumnIfMissing(connection, "users", "free_call_used_at", "TEXT NULL");
        AddColumnIfMissing(connection, "calls", "free_seconds", "INTEGER NULL");
        AddColumnIfMissing(connection, "calls", "paid_minutes", "INTEGER NULL");

        using var referralIndex = connection.CreateCommand();
        referralIndex.CommandText = """
            CREATE UNIQUE INDEX IF NOT EXISTS ux_users_referral_code ON users(referral_code) WHERE referral_code IS NOT NULL;
            CREATE INDEX IF NOT EXISTS ix_users_referred_by ON users(referred_by) WHERE referred_by IS NOT NULL;
            CREATE INDEX IF NOT EXISTS ix_calls_user_created ON calls(user_id, created_at);
            CREATE INDEX IF NOT EXISTS ix_calls_status ON calls(status);
            CREATE INDEX IF NOT EXISTS ix_ton_payments_client ON ton_payments(client_id);
            CREATE INDEX IF NOT EXISTS ix_stripe_payments_client ON stripe_payments(client_id);
            CREATE INDEX IF NOT EXISTS ix_users_partner ON users(partner_id) WHERE partner_id IS NOT NULL;
            CREATE INDEX IF NOT EXISTS ix_partner_payouts_partner ON partner_payouts(partner_id);
            CREATE INDEX IF NOT EXISTS ix_oauth_grants_user ON oauth_grants(user_id);
            CREATE INDEX IF NOT EXISTS ix_oauth_grants_previous_refresh ON oauth_grants(previous_refresh_hash) WHERE previous_refresh_hash IS NOT NULL;
            """;
        referralIndex.ExecuteNonQuery();

        using var tonIndex = connection.CreateCommand();
        tonIndex.CommandText = "CREATE UNIQUE INDEX IF NOT EXISTS ux_ton_payments_external_id ON ton_payments(external_id)";
        tonIndex.ExecuteNonQuery();

        using var telegramUserIndex = connection.CreateCommand();
        telegramUserIndex.CommandText = "CREATE UNIQUE INDEX IF NOT EXISTS ux_users_telegram_id ON users(telegram_id) WHERE telegram_id IS NOT NULL";
        telegramUserIndex.ExecuteNonQuery();

        using var googleUserIndex = connection.CreateCommand();
        googleUserIndex.CommandText = "CREATE UNIQUE INDEX IF NOT EXISTS ux_users_google_id ON users(google_id) WHERE google_id IS NOT NULL";
        googleUserIndex.ExecuteNonQuery();

        using var facebookUserIndex = connection.CreateCommand();
        facebookUserIndex.CommandText = "CREATE UNIQUE INDEX IF NOT EXISTS ux_users_facebook_id ON users(facebook_id) WHERE facebook_id IS NOT NULL";
        facebookUserIndex.ExecuteNonQuery();
    }

    private static void AddColumnIfMissing(SqliteConnection connection, string table, string column, string type)
    {
        using var check = connection.CreateCommand();
        check.CommandText = $"PRAGMA table_info({table})";
        using var reader = check.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {type}";
        alter.ExecuteNonQuery();
    }
}
