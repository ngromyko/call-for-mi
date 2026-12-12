# Call For Me

ASP.NET Core backend for AI-assisted outbound phone calls through Twilio ConversationRelay.

The project also includes a responsive personal-use web interface for calling services in another
language. Open `http://localhost:5226` after starting the app.

## Features

- Starts outbound calls with Twilio Programmable Voice.
- Receives live ConversationRelay transcripts over WebSocket.
- Generates an automatic response and three operator suggestions.
- Lets an operator send a custom response or toggle autopilot.
- Shows the other person's speech together with a translation into the user's language.
- Keeps quick replies as separate display text and translated spoken text.
- Publishes live updates through SignalR.
- Persists call history, balances, and promo codes to SQLite.
- Uses a React frontend split into components, with Russian and English UI localization.
- Includes an admin promo-code cabinet and a promo-code balance flow.
- Includes a small MCP stdio server so Codex/ChatGPT-style clients can call the service tools.
- Starts only real Twilio calls; demo and simulated calls are disabled.

## How a call is driven

Twilio ConversationRelay turns the other side's speech into text and speaks our replies. The
`CallAgentSession` (see `Services/CallAgent.cs`) decides what to do after every event:

- **say** – talk to a live person;
- **wait** – stay silent: hold/queue announcements, "one moment please", unfinished menus;
- **press** – press keypad digits in an automated phone menu;
- **hangup** – say goodbye and end the call (goal reached, voicemail, dead line).

It also joins sentences split by speech recognition, drops answers that became stale while the
other side kept talking, checks the line after long silence, asks the user when information is
missing (`agent.pendingQuestion`), and never drops the call when an AI request fails.
Timings live in the optional `CallAgent` config section (`ReplyDebounceMs`, `OpeningDelayMs`,
`SilenceNudgeSeconds`, `MaxHoldMinutes`, `MaxCallMinutes`). Optional voice settings:
`Twilio:TtsProvider`, `Twilio:Voice`, `Twilio:TranscriptionProvider`, `Twilio:SpeechModel`,
`Twilio:EchoPromptFiltering` (on by default), `Twilio:FluxForSupportedLanguages` (Deepgram Flux speech recognition for
English, Russian, German, Spanish, French, Italian and the other Flux languages; on by default), `Twilio:TurnDetection` (Twilio's end-of-turn model, off by default),
and `AI:ReasoningEffort` for faster live answers.

Tests: `dotnet test` (simulated calls, no Twilio or OpenAI needed). To check the prompts against
the real model, set `CALLFORME_LIVE_AI_KEY` and run `dotnet test --filter LiveBrainProbe`.

## Run locally

```powershell
dotnet run --project src/CallForMe.Api
```

The API listens on `http://localhost:5226` by default.

The personal calling interface is available at the root URL. API discovery is available at `/api`
and health information at `/health`.

The app stores its data in `src/CallForMe.Api/data/callforme.db` by default. On first startup after
upgrading from the older JSON version, existing calls from `data/calls.json` are imported into
SQLite if the `calls` table is empty.

## Frontend

The frontend source lives in `src/CallForMe.Api/ClientApp` and builds into `src/CallForMe.Api/wwwroot`.

```powershell
cd src/CallForMe.Api/ClientApp
npm install
npm run build
```

The built site loads a hashed `/assets/index-*.js` bundle; the old monolithic `wwwroot/app.js` is no longer used.
UI localization is in `ClientApp/src/i18n/locales.js`. To add another site language, add it to
`availableLocales` and add a matching dictionary in `messages`.

If Twilio or OpenAI are not configured, the UI shows a setup screen with the missing keys. You can
paste OpenAI and Twilio credentials directly in that screen; the app saves them to
`src/CallForMe.Api/appsettings.Local.json`, which is ignored by git. The same screen also keeps the
PowerShell `dotnet user-secrets` commands for manual setup.

Create a real call after configuring Twilio and OpenAI:

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5226/api/calls `
  -ContentType application/json `
  -Body '{"phoneNumber":"+48123456789","prompt":"Узнай свободное время для записи к врачу","userLanguage":"ru-RU","language":"pl-PL","autoPilot":false}'
```

## Real Twilio configuration

Use environment variables or .NET user secrets. Do not commit credentials.

The app also recognizes common environment variable names:

- `OPENAI_API_KEY`
- `TWILIO_ACCOUNT_SID`
- `TWILIO_AUTH_TOKEN`
- `TWILIO_FROM_NUMBER` or `TWILIO_PHONE_NUMBER`
- `TWILIO_PUBLIC_BASE_URL`
- `TELEGRAM_CLIENT_ID`

```powershell
dotnet user-secrets init --project src/CallForMe.Api
dotnet user-secrets set "Twilio:Enabled" "true" --project src/CallForMe.Api
dotnet user-secrets set "Twilio:AccountSid" "AC..." --project src/CallForMe.Api
dotnet user-secrets set "Twilio:AuthToken" "..." --project src/CallForMe.Api
dotnet user-secrets set "Twilio:FromNumber" "+1..." --project src/CallForMe.Api
dotnet user-secrets set "Twilio:PublicBaseUrl" "https://your-public-domain" --project src/CallForMe.Api
dotnet user-secrets set "AI:Enabled" "true" --project src/CallForMe.Api
dotnet user-secrets set "AI:ApiKey" "..." --project src/CallForMe.Api
```

The AI provider is chosen by `AI:Provider`: `openai` (Responses API, default model `gpt-6-luna`) or `anthropic` (Claude Messages API, default model `claude-haiku-5-5`). When it is not set, a key starting with `sk-ant-` selects Claude. `AI:Model` overrides the model; the admin page has the same switch.

Telegram login uses the current Telegram Login library. Create a bot through BotFather, configure
the site domain, get the Telegram Login `Client ID`, then configure:

```powershell
dotnet user-secrets set "TelegramAuth:Enabled" "true" --project src/CallForMe.Api
dotnet user-secrets set "TelegramAuth:ClientId" "1234567890" --project src/CallForMe.Api
```

Google sign-in needs only an OAuth client ID (Google Cloud -> APIs & Services -> Credentials -> OAuth client ID ->
Web application, with the site in Authorized JavaScript origins). Paste it on the admin page (Settings -> Sign in
with Google) or set `GOOGLE_CLIENT_ID`. The client ID is public; no client secret is used. The server checks the
Google ID token's signature, audience and expiry, and matches accounts by Google's stable user id.

`Twilio:PublicBaseUrl` must be an HTTPS address reachable by Twilio. The service derives the
ConversationRelay `wss://` endpoint from that address.

## Live client

Connect a SignalR client to `/hubs/calls`, call `SubscribeCall(callId)`, and listen for:

- `CallUpdated`
- `TranscriptAdded`

## Promo codes and balance

Admin users can open settings in the UI and create promo codes with a balance amount and optional
activation limit. Users enter a promo code from the sidebar; the balance is tied to a browser client
id stored in local storage.

TON and USDT top-ups use an admin-owned wallet address. Create or open a wallet in Tonkeeper, use
Receive -> TON, and paste only the public address into the admin settings. Do not paste a seed phrase
or private key into the app. For USDT on TON, use the same TON wallet address and set the network to
`TON`; the generated QR code uses Tonkeeper transfer links and the official USDt-on-TON jetton master
address.

### Card and BLIK top-ups (Stripe)

Customers can also buy credits by card, Apple Pay, Google Pay or BLIK on a Stripe Checkout page. Card details are
entered on Stripe's page and never reach this server.

1. Open the admin page, tab "Payments", section "Card and BLIK (Stripe)".
2. Paste the secret key from the Stripe Dashboard (Developers -> API keys). Start with a test key (`sk_test_...`).
3. Choose the currency customers pay in and the price of one credit in that currency. Credits themselves stay in USD.
   BLIK is offered only when the currency is `pln` and BLIK is switched on in the Stripe Dashboard (Settings -> Payment methods).
4. In Stripe (Developers -> Webhooks) add an endpoint `https://your-domain/api/stripe/webhook` subscribed to
   `checkout.session.completed` and `checkout.session.async_payment_succeeded`, and paste its signing secret (`whsec_...`).

The keys are saved to `appsettings.Local.json` like the other settings. The same values can come from the environment:
`STRIPE_SECRET_KEY` and `STRIPE_WEBHOOK_SECRET`; currency and price live in the `StripePayments` config section
(`Currency`, `PricePerCredit`, `MinCredits`, `MaxCredits`).

Credits are added only after Stripe confirms the payment: through the signed webhook, or when the customer returns from
the payment page and the app asks Stripe about that page. Each payment is credited once, even if both happen.

Relevant endpoints:

- `POST /api/stripe/checkout`
- `POST /api/stripe/checkout/{reference}/check`
- `POST /api/stripe/webhook`
- `GET /api/admin/stripe-payments`
- `GET /api/balance/{clientId}`
- `POST /api/promocodes/redeem`
- `GET /api/admin/promocodes`
- `POST /api/admin/promocodes`
- `PATCH /api/admin/promocodes/{id}`

## MCP server

### Remote (one link)

The site itself is an MCP server at `/mcp` (JSON-RPC over HTTP POST). A user creates a connection key in
the app (Account → Connect an AI assistant) and gets a personal link `https://callforme.xyz/mcp/cfm_…` to
paste as a custom connector; clients that send headers can use `https://callforme.xyz/mcp` with
`Authorization: Bearer cfm_…`. The key is stored only as a hash, is shown once, and can be replaced or
revoked in the app. Tools: `create_call`, `preview_call` (price, language and balance check before a call; dials nothing), `get_call`, `list_calls`, `send_call_message`, `set_autopilot`,
`end_call`, `get_balance`, `get_stats`, `top_up` (GRAM / USDT payment details and wallet links), `check_payment`,
`redeem_promo_code`. The same key also works as a bearer token for the HTTP API.

### Local stdio

Run the MCP stdio server with (`CALLFORME_API_KEY` with a connection key works instead of the
username and password):

```powershell
$env:CALLFORME_API_URL = "http://localhost:5226"   # or https://callforme.xyz
$env:CALLFORME_USERNAME = "your-username"
$env:CALLFORME_PASSWORD = "your-password"
dotnet run --project src/CallForMe.Mcp
```

The MCP server signs in to the HTTP API with that account (it does not read the database) and exposes
tools for listing/creating calls, sending messages, switching autopilot, ending calls, reading the
balance and redeeming promo codes. The promo-code admin tools need the admin account: set
`CALLFORME_USERNAME=admin` with its password, or only `CALLFORME_ADMIN_PASSWORD`. Secret codes
(PINs, phone-banking codes) are deliberately not available through MCP: they are entered only in the app.

## Email

The welcome letter goes out once per account, after the first sign-in that gives an email address
(Google today), in the language the site was shown in. It is sent through the shared mail service in
`mailer/` (see `mailer/README.md`) in the background, so signing in never waits for it or fails
because of it. Settings: `Mail:ServiceUrl` / `MAILER_URL` (the mailer's address) and
`Mail:ProjectKey` / `MAILER_KEY` (the key the mailer knows as `MAILER_KEY_CALLFORME`). Without
both, no mail is sent and accounts keep waiting for their welcome until it is configured. A failed
send is tried again at the next sign-in.

## Production notes

- SQLite is fine for one API instance. Use PostgreSQL before running multiple API instances.
- Put the service behind HTTPS and keep Twilio signature validation enabled.
- WebSocket handshakes and HTTP callbacks are validated with `X-Twilio-Signature`.
- Add authentication and authorization before exposing operator endpoints.
- Confirm recording and AI-disclosure requirements for every calling jurisdiction.

## GitHub Actions deploy

The `.github/workflows/deploy.yml` workflow builds the React frontend, publishes the ASP.NET API as
a self-contained Linux x64 app, uploads it over SSH, preserves the server `data` directory and
`appsettings.Local.json`, then restarts the API.

It runs on pushes to `main` and can also be started manually from the GitHub Actions tab.

Repository secrets required:

- `DEPLOY_HOST` - server IP or hostname.
- `DEPLOY_USER` - SSH user.
- `DEPLOY_SSH_KEY` - private SSH key allowed on the server.

Optional repository secrets:

- `DEPLOY_PORT` - SSH port, defaults to `22`.
- `DEPLOY_PATH` - app directory, defaults to `/home/skynet/call-for-mi`.
- `STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET` - turn on card and BLIK top-ups. The deploy hands them to the
  started API as environment variables; keys saved on the admin page take precedence.
