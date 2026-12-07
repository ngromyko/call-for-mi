# mailer

One small mail service for all portfolio projects. A project sends one HTTP request
("send the `welcome` mail to this address, in Ukrainian"); the service renders the branded HTML
template and hands it to the mail provider (Resend by default, Amazon SES as an option).

- Node 20+, **no dependencies** (`npm install` is not needed).
- Templates: `welcome`, `low-balance`. Six languages: `en`, `ru`, `uk`, `pl`, `es`, `de`.
- Table layout with inline styles: renders in Gmail, Outlook (including the Word engine) and phone mail apps.
- Every non-transactional mail has a signed unsubscribe link and `List-Unsubscribe` / one-click headers
  (what Gmail and Yahoo require from bulk senders). The service remembers unsubscribes per project and
  skips those addresses.
- The folder is self-contained: it can be moved to its own repository as it is.

## Run it

```sh
cd mailer
npm test                 # unit and HTTP tests (node:test)
npm run preview          # writes preview/<project>/<template>.<lang>.html (+ .txt) and preview/index.html
npm start                # the HTTP service, settings from the environment (see .env.example)
```

`npm run preview -- callforme` renders one project only. Open `preview/index.html` in a browser to see all of them.

Without `RESEND_API_KEY` the service uses the `outbox` provider: nothing is sent, each mail is written
to `data/outbox/` as an `.html` file. Handy for trying it locally.

## Send a mail (what a project does)

```http
POST https://<mailer>/send
Authorization: Bearer <the project's key>
Content-Type: application/json

{
  "template": "welcome",
  "to": "olena@example.com",
  "language": "uk",
  "data": { "name": "Olena" },
  "idempotencyKey": "welcome-6f1c…"
}
```

Answers:

| Status | Body | Meaning |
|---|---|---|
| 200 | `{ "sent": true, "id": "…" }` | Handed to the provider. |
| 200 | `{ "sent": false, "reason": "unsubscribed" }` | The address unsubscribed from this project; nothing sent. |
| 400 | `{ "error": "…" }` | Unknown template, bad address, missing data (e.g. `balance` for `low-balance`). |
| 401 | | Wrong project key. |
| 502 | `{ "error": "…", "detail": "…" }` | The provider refused (bad API key, domain not verified…). |

- `language` may be a full tag (`uk-UA`); anything not in the six becomes the project's `defaultLanguage`.
- `idempotencyKey` is optional. With Resend, the same key within 24 hours sends only once, so retries are safe.
- `POST /render` takes the same body and returns `{ subject, html, text }` without sending.
- `GET /health` shows the provider and the loaded projects.

Template data:

| Template | data |
|---|---|
| `welcome` | `name` (optional, first name for the greeting); `primaryUrl`, `secondaryUrl` (optional, override the project's links) |
| `low-balance` | `balance` (required, already formatted, e.g. `"1,20 кредита"`); `minutes` (optional, e.g. `"3 минуты"`); `primaryUrl` (optional) |

The sending app formats numbers and names in the user's language: the mailer only places them.

Any stack can call it. From C# it is one `HttpClient` POST (see CallForMe's
`src/CallForMe.Api/Services/WelcomeEmailService.cs`); from Node it is one `fetch`; from a shell:

```sh
curl -X POST "$MAILER_URL/send" -H "Authorization: Bearer $MAILER_KEY" -H "Content-Type: application/json" \
  -d '{"template":"welcome","to":"me@example.com","language":"ru","data":{"name":"Ольга"}}'
```

## Add a project

1. Create `projects/<id>.json` (copy `projects/callforme.json`):
   - `id`: lowercase name; `keyEnv`: the environment variable that holds this project's key.
   - `from`: the sender, on a domain verified at the provider, e.g. `"MyApp <hello@myapp.com>"`; `replyTo` optional.
   - `siteUrl`, `defaultLanguage`.
   - `brand`: `name`, `logoUrl` (a hosted PNG, at least 88×88; SVG does not show in Gmail/Outlook) and the colours
     `accent`, `accentText`, `accentSoft`, `background`, `surface`, `text`, `muted`, `line`.
   - `links`: the buttons' targets: `makeCall` (primary of `welcome`), `connectAi` (secondary of `welcome`),
     `topUp` (primary of `low-balance`). Names are generic enough to reuse: `makeCall` is just "the main action".
   - `copy`: optional wording per template and language. Any key overrides the default in `src/copy.js`
     (`subject`, `preheader`, `tagline`, `heading`, `headingNoName`, `intro`, `steps`, `primaryLabel`,
     `secondaryTitle`, `secondaryNote`, `secondaryLabel`, `body`, `detail`). Placeholders: `{brand}`, `{name}`,
     `{balance}`, `{minutes}`, or any other `data` field. Without `secondaryLabel` the welcome has no second button.
2. Make a key (`openssl rand -hex 32`), put it in the mailer's environment under `keyEnv`, and in the project's config.
3. Verify the project's sending domain at the provider (DNS records below), then `npm run preview -- <id>` and look.

## Add a template

Add an entry to `TEMPLATES` in `src/render.js` (`transactional: true` for mail the user asked for, like a
password reset: no unsubscribe link, never suppressed), its default wording for all six languages in
`TEMPLATE_COPY` in `src/copy.js`, sample data in `scripts/preview.js`, and a test. The test
"every template renders in every language" fails if a language or a placeholder is missing.

## Change the provider

`src/providers.js`: a provider is `{ name, send(message) }`. `MAIL_PROVIDER=resend|ses|outbox` picks one.
SES needs `npm install @aws-sdk/client-sesv2` and the usual `AWS_REGION` / `AWS_ACCESS_KEY_ID` /
`AWS_SECRET_ACCESS_KEY`. Another provider is one more function next to these.

## Deploy

Settings: see `.env.example`. The service listens on `127.0.0.1:8787`; only `/unsubscribe` must be reachable
from the internet (mail apps and people open it), `/send` should stay internal or at least behind HTTPS.

On a Linux server next to the apps:

```sh
sudo mkdir -p /opt/mailer && sudo cp -r mailer/* /opt/mailer/
sudo install -m 600 /dev/null /etc/mailer.env   # then fill it with the variables from .env.example
sudo cp /opt/mailer/deploy/mailer.service /etc/systemd/system/ && sudo systemctl daemon-reload
sudo systemctl enable --now mailer
```

nginx, for a public `MAILER_PUBLIC_URL=https://mail.example.com`:

```nginx
location /unsubscribe { proxy_pass http://127.0.0.1:8787; }
```

The unsubscribe list is `data/suppressions.json`; back it up with the rest of the server's data.

## DNS for a sending domain (Resend)

Resend shows the exact records after "Add domain". Typically, for a subdomain like `send.example.com`:
an `MX` and a `TXT` (SPF, `v=spf1 include:amazonses.com ~all`) on `send`, and a `TXT` (DKIM) on
`resend._domainkey`. Add a DMARC record too, e.g. `_dmarc` → `v=DMARC1; p=none; rua=mailto:you@example.com`.
Mail is only delivered once Resend shows the domain as verified.
