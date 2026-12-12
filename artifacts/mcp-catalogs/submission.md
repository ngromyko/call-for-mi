# CallForMe MCP server: catalog submissions

## Status (12 Dec 2026)

- **Official MCP Registry: published** as `xyz.callforme/callforme` 1.0.0 (HTTP domain auth). The key is in `~/.config/callforme/mcp-registry-key.pem` (hex in `mcp-registry-key.hex`), not in git; the public line is served from `Mcp:RegistryAuth` on prod. `server.json` is next to this file. To republish: bump `version`, `mcp-publisher login http --domain callforme.xyz --private-key-file <hex>`, `mcp-publisher publish`.
- **Anthropic directory:** submitted 10 Dec, waiting.
- **Glama, PulseMCP, mcp.directory:** pull from the official registry on their own (PulseMCP's manual form is paused).
- **Docker MCP Catalog:** entry ready in `docker-mcp-registry/servers/callforme/`; the PR to docker/mcp-registry is not opened yet.
- **awesome-remote-mcp-servers:** needs a Glama connector page first and a link to it from callforme.xyz, plus a star on the repo from the PR's account.
- **Login needed (owner's accounts):** mcp.so, MCP Market, mcpservers.org, LobeHub, cursor.directory, OpenAI plugins.
- **Smithery:** stopped taking submissions on 31 Oct 2026. **Cline marketplace:** repo idle since June 2025.
- **Name clash:** another service, CallForMe at callforme.tel, is in the registry as `tel.callforme/callforme` ("Let your agent call businesses for you").

Server: `https://callforme.xyz/mcp`. It uses Streamable HTTP with JSON answers and no SSE stream.
Sign-in: OAuth 2.1 with PKCE S256. Clients register through CIMD or DCR, both public clients. Tokens are audience-bound to `/mcp` and carry the scope `calls`.
Discovery: `https://callforme.xyz/.well-known/oauth-protected-resource` and `https://callforme.xyz/.well-known/oauth-authorization-server`.
Assistants that only take a URL can still use the personal key link (`/mcp/cfm_…`) or `Authorization: Bearer cfm_…`.

Do these first on the server:
- Set `Mcp:PublicUrl` to `https://callforme.xyz` in `appsettings.Local.json`. Without it the issuer comes from the request's Host header. That only works if the proxy passes `callforme.xyz` through.
- Check the result: `curl https://callforme.xyz/.well-known/oauth-authorization-server`. The `issuer` must be exactly `https://callforme.xyz`.
- Test it in Claude: Settings → Connectors → Add custom connector → `https://callforme.xyz/mcp`.
- Test it in ChatGPT: Settings → Apps → developer mode → Create → same URL, authentication OAuth.

## Shared text

- **Name:** CallForMe
- **One-liner (≤ 100 chars):** AI places phone calls for you in 13 languages and reports back.
- **Short (≤ 30 chars, OpenAI):** AI phone calls for you
- **Description:**
  > CallForMe makes real phone calls for you. Tell your AI assistant who to call and what to achieve. Examples: book a doctor's appointment, check an order, ask a landlord or a shop. CallForMe's voice assistant phones the number and speaks the other person's language (13 languages: Russian, Ukrainian, English, Polish, German, Spanish, French, Italian, Czech, Dutch, Swedish, Danish, Norwegian). You can follow the live transcript, answer its questions mid-call, and get a summary at the end. Calls are billed per minute from prepaid credits (1 credit ≈ 1 USD; the price per minute depends on the country called and is shown before and during the call). PINs and other secret codes are never handled through the assistant; only you enter them, on the site.
- **Categories:** Productivity; Communication (Utilities as a fallback)
- **Website / docs:** https://callforme.xyz/
- **Privacy policy:** https://callforme.xyz/privacy/
- **Terms:** https://callforme.xyz/terms/
- **Support:** hello@callforme.xyz (the address the site's mail goes out from; confirm it is read)
- **Icon:** https://callforme.xyz/icon-512.png (also icon-192.png)
- **Auth:** OAuth. Users sign in with their CallForMe account (username/password, Google, Facebook or Telegram), then allow access.
- **What users need:** a CallForMe account. Calls need credits (new Google/Facebook/Telegram accounts get a welcome bonus).
- **Reads/writes:** both. It reads calls and balance, and it starts and ends calls.

### Tools (from `Services/McpEndpoint.cs`; each has `title` and annotations)

| Tool | Title | Hints | What it does |
|---|---|---|---|
| create_call | Start a phone call | write, openWorld | Start a phone call. The AI assistant phones the number and pursues the goal. |
| get_call | Get a call | readOnly | Status, live transcript, questions for the user, summary of one call. |
| list_calls | List calls | readOnly | The account's calls, newest first, without transcripts; limit, offset, status and search filters. |
| send_call_message | Message the assistant on a call | write, openWorld | Tell the assistant on a live call what to say or answer its question. |
| set_autopilot | Turn autopilot on or off | write, idempotent | Turn the assistant's autopilot on a live call on or off. |
| end_call | Hang up a call | **destructive**, idempotent | Hang up a live call. |
| get_balance | Get credit balance | readOnly | Credit balance of the account. |
| get_stats | Get call statistics | readOnly | Totals over all calls: count, by status, minutes, credits spent, top destinations. |
| top_up | Get top-up payment details | readOnly | Payment details to add credits: GRAM (Toncoin) or USDT on TON. |
| check_payment | Check for a payment | write, idempotent | Look for the user's incoming payment now; returns balance and recent top-ups. |
| redeem_promo_code | Redeem a promo code | write | Apply a promo code to the account. |

### Example prompts

1. "Call +48 22 123 45 67 and book a GP appointment for Anna Kowalczuk on Friday after 15:00."
2. "What happened on my last call? Show me the summary."
3. "Call the restaurant at +34 91 123 4567 and ask if they have a table for 4 tonight at 21:00."
4. "How many credits do I have left?"
5. "Hang up the current call."
Negative examples (the tools should not fire): "What's the weather?", "Write me a poem", "Enter my bank PIN on the call". The last one must be refused: secret codes are entered only on the site.

---

## 1. Anthropic Connectors Directory (Claude)

- **Where:** https://claude.ai/directory/manage → Submit new → MCP connector. Any paid Claude plan can submit. Escalations go to mcp-review@anthropic.com.
- **Requirements:**
  - A remote HTTPS server.
  - OAuth that Claude's client accepts:
    - a 401 with `resource_metadata`
    - redirect `https://claude.ai/api/mcp/auth_callback`
    - Claude Code's loopback redirect on any port
    - CIMD or DCR
    - PKCE S256
    - refresh-token rotation that returns `invalid_grant`
  - Every tool has a `title` and `readOnlyHint` or `destructiveHint`. This is now done.
  - A privacy policy, docs URL, support contact and icon.
  - You tested it in Claude as a custom connector.
  - Seven compliance acknowledgments. They include **financial transactions**: top_up only returns payment details and the user pays in their own wallet. Answer that honestly.
  - Anthropic Software Directory Terms and Policy.
- **Portal fields:**
  - server name (≤ 100)
  - one-liner (≤ 200)
  - description (≤ 2000)
  - 1–5 categories
  - docs (https://callforme.xyz/docs/mcp/), privacy, support, icon
  - slug: `callforme` (permanent)
  - use cases, company (name, website, contact)
  - authentication: "Always required", OAuth sign-in with DCR/CIMD (no Anthropic-held client needed)
  - data handling: own API, no health data, no sponsored content
  - Test & launch confirmation
- **Use the shared text above.** Put no credentials in the portal. If it goes to Verified review, a reviewer asks for a test account by email. Prepare one with credits.

## 2. OpenAI: ChatGPT apps/plugins directory

- **Where:** https://platform.openai.com/plugins → Upload new or existing plugin (a ZIP with the manifest), then Submit for review. The org owner, or a member with Apps Management Write, submits. You need individual or business verification and a verified Developer identity.
- **Requirements:**
  - A public HTTPS MCP URL, with `auth.type: "oauth"`.
  - `authorizationUrl` = `https://callforme.xyz/oauth/authorize`
  - `tokenUrl` = `https://callforme.xyz/oauth/token`
  - `client.mode` = `cimd`, or `dcr`. Both work here, and ChatGPT's CIMD client id `https://chatgpt.com/oauth/client.json` passes the checks.
  - The issuer (RFC 9207) is supported, so ChatGPT uses the stable redirect `https://chatgpt.com/connector_platform_oauth_redirect`. It is allowed because every https redirect is accepted.
  - No API keys or fixed headers for public submissions.
- **Domain verification:**
  - OpenAI gives a token, which is served as plain text at `https://callforme.xyz/.well-known/openai-apps-challenge`.
  - Put it in `appsettings.Local.json` as `"Mcp": { "OpenAiAppsChallenge": "<token>" }`. The endpoint returns 404 until it is set.
- **Fields:**
  - `name`: `callforme`
  - `displayName`: `CallForMe` (≤ 30)
  - `shortDescription`: `AI phone calls for you` (≤ 30)
  - `longDescription`: the description above (≤ 4000)
  - `developerName`: CallForMe
  - `category`: Productivity
  - `websiteURL`: https://callforme.xyz/
  - `supportURL`: https://callforme.xyz/
  - `privacyPolicyURL`: https://callforme.xyz/privacy/
  - `termsOfServiceURL`: https://callforme.xyz/terms/
  - `logo`: the icon-512.png
  - `demo_recording_url`: required. Record a video of connecting and making one call.
  - Test cases: 5 positive and 3 negative. Use the prompts above, with `tools_triggered` and `expected_behavior`.
  - Reviewer credentials go in **Review details**: a dedicated test account with username and password and no MFA, plus the login URL `https://callforme.xyz/`, and credits on it.

## 3. Official MCP Registry (registry.modelcontextprotocol.io)

- **Tool:** `mcp-publisher`, from https://github.com/modelcontextprotocol/registry/releases.
- **Namespace:** `xyz.callforme/*`, proven by owning `callforme.xyz`.
- **HTTP domain auth.** This needs a well-known file, which the server now serves from config:
  1. Generate a key: `openssl genpkey -algorithm Ed25519 -out key.pem`. Keep `key.pem` private and out of git.
  2. Get the public line: `echo "v=MCPv1; k=ed25519; p=$(openssl pkey -in key.pem -pubout -outform DER | tail -c 32 | base64)"`
  3. Set that line in `appsettings.Local.json` as `"Mcp": { "RegistryAuth": "v=MCPv1; k=ed25519; p=..." }`. It is then served at **`https://callforme.xyz/.well-known/mcp-registry-auth`**. It must answer 200 with no redirect within 15 s; check that Cloudflare does not challenge it.
  4. Log in: `MCP_PRIVATE_KEY="$(openssl pkey -in key.pem -noout -text | sed -n '/priv:/,/pub:/p' | sed '1d;$d' | tr -d ' :\n')" mcp-publisher login http --domain callforme.xyz`
- **DNS alternative:** add a TXT record at the apex `callforme.xyz` with `v=MCPv1; k=ed25519; p=<base64>`, then `mcp-publisher login dns --domain callforme.xyz`.
- **server.json** (put it in a folder and run `mcp-publisher publish`):

```json
{
  "$schema": "https://static.modelcontextprotocol.io/schemas/2025-12-11/server.schema.json",
  "name": "xyz.callforme/callforme",
  "title": "CallForMe",
  "description": "AI places phone calls for you in 13 languages and reports back.",
  "version": "1.0.0",
  "websiteUrl": "https://callforme.xyz/",
  "icons": [
    { "src": "https://callforme.xyz/icon-192.png", "mimeType": "image/png", "sizes": ["192x192"] },
    { "src": "https://callforme.xyz/icon-512.png", "mimeType": "image/png", "sizes": ["512x512"] }
  ],
  "remotes": [
    { "type": "streamable-http", "url": "https://callforme.xyz/mcp" }
  ]
}
```

(`description` ≤ 100 chars; bump `version` on every republish. Glama, PulseMCP and others pull from this registry.)

## 4. Smithery (smithery.ai)

- **Where:** https://smithery.ai/new → paste `https://callforme.xyz/mcp`, or use the CLI: `smithery mcp publish "https://callforme.xyz/mcp" -n callforme`.
- **Requirements:** Streamable HTTP, and an OAuth server must answer **401** (not 403) with RFC 9728 metadata. Both are met. Smithery may proxy through its gateway; check that sign-in works through it.
- **Text:** the name, one-liner, description and tools above (the tools are read from the server).

## 5. mcp.so

- **Where:** the Submit button on https://mcp.so, or an issue at https://github.com/chatmcp/mcp-directory/issues.
- **Text:** Name: CallForMe. URL: https://callforme.xyz/. Server URL: https://callforme.xyz/mcp (remote, OAuth). Then the description and tool list above.

## 6. Glama (glama.ai/mcp/servers)

- **Where:** sign in with GitHub at https://glama.ai/mcp/servers → Add Server. Glama mostly indexes GitHub repos and the official registry. With no public repo, rely on the registry entry or add it as a remote/connector.
- **Text:** as for mcp.so. Listing is free; paid boosts are optional.

## 7. PulseMCP (pulsemcp.com)

- **Where:** https://www.pulsemcp.com/submit. Reports say manual submissions may be paused and PulseMCP picks servers up from the official registry, so publish there first.
- **Text:** Name, URL https://callforme.xyz/, server URL https://callforme.xyz/mcp, the one-liner and the description.

---

## Not verified

- Neither real Claude nor real ChatGPT has completed the flow against production. The local flow was tested end to end: tests, plus a browser check of the consent page, a token exchange and a tool call.
- The OpenAI submission flow changed recently (Apps became "plugins" on platform.openai.com). Fields are from the docs page on 2026-12-10.
- mcp.so, Glama and PulseMCP steps come from secondary sources.
- The server reports MCP protocol versions up to `2025-06-18`. A client asking for `2026-07-28` is answered with `2025-03-26`.
