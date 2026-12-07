import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";

// A provider is one object: { name, send(message) -> Promise<{ id }> }.
// message = { from, to, replyTo, subject, html, text, headers, idempotencyKey }.
// To add one (Postmark, Mailgun…), write a create function like these and add it to createProvider.

export function createProvider(env = process.env, fetchImpl = fetch) {
  const name = (env.MAIL_PROVIDER || (env.RESEND_API_KEY ? "resend" : "outbox")).toLowerCase();
  switch (name) {
    case "resend":
      return createResendProvider(env.RESEND_API_KEY, fetchImpl);
    case "ses":
      return createSesProvider(env);
    case "outbox":
      return createOutboxProvider(env.MAILER_OUTBOX_DIR || "data/outbox");
    default:
      throw new Error(`Unknown MAIL_PROVIDER "${name}" (resend, ses or outbox).`);
  }
}

// https://resend.com/docs/api-reference/emails/send-email
export function createResendProvider(apiKey, fetchImpl = fetch) {
  if (!apiKey) throw new Error("RESEND_API_KEY is not set.");
  return {
    name: "resend",
    async send(message) {
      const response = await fetchImpl("https://api.resend.com/emails", {
        method: "POST",
        headers: {
          Authorization: `Bearer ${apiKey}`,
          "Content-Type": "application/json",
          ...(message.idempotencyKey ? { "Idempotency-Key": message.idempotencyKey } : {})
        },
        body: JSON.stringify({
          from: message.from,
          to: [message.to],
          reply_to: message.replyTo || undefined,
          subject: message.subject,
          html: message.html,
          text: message.text,
          headers: message.headers
        }),
        signal: AbortSignal.timeout(15000)
      });
      const body = await response.json().catch(() => ({}));
      if (!response.ok) {
        throw new ProviderError(`Resend answered ${response.status}: ${body.message || body.name || "no details"}`, response.status);
      }
      return { id: body.id };
    }
  };
}

// Amazon SES v2. Needs `npm install @aws-sdk/client-sesv2` and the usual AWS_REGION /
// AWS_ACCESS_KEY_ID / AWS_SECRET_ACCESS_KEY variables. Not used by default.
export function createSesProvider(env) {
  return {
    name: "ses",
    async send(message) {
      const { SESv2Client, SendEmailCommand } = await import("@aws-sdk/client-sesv2");
      const client = new SESv2Client({ region: env.AWS_REGION });
      const result = await client.send(new SendEmailCommand({
        FromEmailAddress: message.from,
        Destination: { ToAddresses: [message.to] },
        ReplyToAddresses: message.replyTo ? [message.replyTo] : undefined,
        Content: {
          Simple: {
            Subject: { Data: message.subject, Charset: "UTF-8" },
            Body: { Html: { Data: message.html, Charset: "UTF-8" }, Text: { Data: message.text, Charset: "UTF-8" } },
            Headers: Object.entries(message.headers ?? {}).map(([Name, Value]) => ({ Name, Value }))
          }
        }
      }));
      return { id: result.MessageId };
    }
  };
}

// Local development: writes each mail as an .html file instead of sending it.
export function createOutboxProvider(dir) {
  return {
    name: "outbox",
    async send(message) {
      mkdirSync(dir, { recursive: true });
      const id = `${Date.now()}-${message.to.replace(/[^a-z0-9]+/gi, "_")}`;
      writeFileSync(join(dir, `${id}.html`), message.html);
      writeFileSync(join(dir, `${id}.json`), JSON.stringify({ ...message, html: undefined }, null, 2));
      return { id };
    }
  };
}

export class ProviderError extends Error {
  constructor(message, status) {
    super(message);
    this.status = status;
  }
}
