import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdtempSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { loadProjects, findProjectByKey } from "../src/projects.js";
import { renderEmail, TEMPLATES } from "../src/render.js";
import { LANGUAGES } from "../src/copy.js";
import { SuppressionList, unsubscribeUrl, verifyUnsubscribe } from "../src/unsubscribe.js";
import { createResendProvider } from "../src/providers.js";
import { createApp } from "../src/server.js";

const projects = loadProjects();
const callforme = projects.get("callforme");
const SECRET = "test-secret-0123456789";
const KEY = "project-key-0123456789abcdef";
const env = { [callforme.keyEnv]: KEY };

test("every template renders in every language without leftover placeholders", () => {
  for (const template of Object.keys(TEMPLATES)) {
    for (const language of LANGUAGES) {
      const mail = renderEmail(callforme, template, {
        language,
        data: { name: "Olena", balance: "1.20 credits", minutes: "3 min" },
        unsubscribeUrl: "https://mail.example/unsubscribe?x"
      });
      assert.equal(mail.language, language);
      assert.ok(mail.subject.length > 5);
      assert.doesNotMatch(mail.html + mail.text + mail.subject, /\{\w+\}/, `${template}/${language}`);
      assert.match(mail.html, new RegExp(`<html lang="${language}"`));
      assert.match(mail.html, /https:\/\/mail\.example\/unsubscribe/, "non-transactional mail has an unsubscribe link");
    }
  }
});

test("welcome has the two buttons and the user's language", () => {
  const mail = renderEmail(callforme, "welcome", { language: "ru-RU", data: { name: "Ольга" }, unsubscribeUrl: "https://u" });
  assert.equal(mail.language, "ru");
  assert.match(mail.html, /Сделать звонок/);
  assert.match(mail.html, /Подключить к своему ИИ-агенту/);
  assert.match(mail.html, /href="https:\/\/callforme\.xyz\/\?action=new-call"/);
  assert.match(mail.html, /href="https:\/\/callforme\.xyz\/\?action=connect-ai"/);
  assert.match(mail.html, /Ольга/);
});

test("unknown language falls back to the project's default, no name uses the plain heading", () => {
  const mail = renderEmail(callforme, "welcome", { language: "fr", unsubscribeUrl: "https://u" });
  assert.equal(mail.language, "en");
  assert.match(mail.html, /Welcome to CallForMe!/);
});

test("data is escaped and only http(s) links are used", () => {
  const mail = renderEmail(callforme, "welcome", {
    language: "en",
    data: { name: "<script>x</script>", primaryUrl: "javascript:alert(1)" },
    unsubscribeUrl: "https://u"
  });
  assert.doesNotMatch(mail.html, /<script>/);
  assert.match(mail.html, /&lt;script&gt;/);
  assert.doesNotMatch(mail.html, /javascript:/);
});

test("low-balance needs a balance", () => {
  assert.throws(() => renderEmail(callforme, "low-balance", { language: "en", data: {}, unsubscribeUrl: "https://u" }));
});

test("unsubscribe links are signed", () => {
  const link = new URL(unsubscribeUrl("https://mail.example", SECRET, "callforme", "A@B.com"));
  assert.deepEqual(verifyUnsubscribe(SECRET, link.searchParams), { projectId: "callforme", email: "a@b.com" });
  link.searchParams.set("e", Buffer.from("other@b.com").toString("base64url"));
  assert.equal(verifyUnsubscribe(SECRET, link.searchParams), null);
});

test("project keys come from the environment", () => {
  assert.equal(findProjectByKey(projects, KEY, env)?.id, "callforme");
  assert.equal(findProjectByKey(projects, "wrong-key-0123456789", env), null);
  assert.equal(findProjectByKey(projects, KEY, {}), null);
});

test("resend provider posts the message with the idempotency key", async () => {
  let request;
  const provider = createResendProvider("re_test", async (url, init) => {
    request = { url, init };
    return new Response(JSON.stringify({ id: "abc" }), { status: 200 });
  });
  const result = await provider.send({ from: "A <a@x.io>", to: "b@x.io", subject: "S", html: "<p>h</p>", text: "h", headers: {}, idempotencyKey: "k1" });
  assert.equal(result.id, "abc");
  assert.equal(request.url, "https://api.resend.com/emails");
  assert.equal(request.init.headers["Idempotency-Key"], "k1");
  assert.deepEqual(JSON.parse(request.init.body).to, ["b@x.io"]);
});

// ---- The HTTP service, end to end with a fake provider -------------------------------------

function makeApp() {
  const sent = [];
  const provider = { name: "fake", send: async message => { sent.push(message); return { id: `m${sent.length}` }; } };
  const suppressions = new SuppressionList(join(mkdtempSync(join(tmpdir(), "mailer-")), "s.json"));
  const handler = createApp({ projects, provider, suppressions, publicUrl: "https://mail.example", secret: SECRET, env, log: {} });
  return { handler, sent, suppressions };
}

async function call(handler, method, path, { body, token, form } = {}) {
  const { Readable } = await import("node:stream");
  const req = Readable.from(body ? [Buffer.from(JSON.stringify(body))] : form ? [Buffer.from(form)] : []);
  Object.assign(req, { method, url: path, headers: token ? { authorization: `Bearer ${token}` } : {} });
  return new Promise((resolve, reject) => {
    const res = {
      headersSent: false,
      writeHead(status, headers) { this.status = status; this.headers = headers; this.headersSent = true; },
      end(text) { resolve({ status: this.status, text, json: () => JSON.parse(text) }); }
    };
    handler(req, res).catch(reject);
  });
}

test("POST /send needs the project key", async () => {
  const { handler, sent } = makeApp();
  const response = await call(handler, "POST", "/send", { body: { template: "welcome", to: "a@b.com" }, token: "nope-nope-nope-nope" });
  assert.equal(response.status, 401);
  assert.equal(sent.length, 0);
});

test("POST /send renders and sends with unsubscribe headers, then respects the unsubscribe", async () => {
  const { handler, sent } = makeApp();
  const body = { template: "welcome", to: "Olena@Example.com", language: "uk", data: { name: "Olena" }, idempotencyKey: "welcome-1" };
  const first = await call(handler, "POST", "/send", { body, token: KEY });
  assert.equal(first.status, 200);
  assert.equal(first.json().sent, true);
  assert.equal(sent[0].to, "olena@example.com");
  assert.equal(sent[0].from, callforme.from);
  assert.equal(sent[0].idempotencyKey, "callforme:welcome-1");
  assert.match(sent[0].subject, /CallForMe/);
  assert.equal(sent[0].headers["List-Unsubscribe-Post"], "List-Unsubscribe=One-Click");

  const link = sent[0].headers["List-Unsubscribe"].slice(1, -1).replace("https://mail.example", "");
  const confirm = await call(handler, "GET", link);
  assert.equal(confirm.status, 200);
  assert.match(confirm.text, /<form method="post">/);
  const done = await call(handler, "POST", link, { form: "List-Unsubscribe=One-Click" });
  assert.equal(done.status, 200);

  const second = await call(handler, "POST", "/send", { body, token: KEY });
  assert.deepEqual(second.json(), { sent: false, reason: "unsubscribed" });
  assert.equal(sent.length, 1);
});

test("POST /send rejects bad input", async () => {
  const { handler } = makeApp();
  assert.equal((await call(handler, "POST", "/send", { body: { template: "welcome", to: "not-an-email" }, token: KEY })).status, 400);
  assert.equal((await call(handler, "POST", "/send", { body: { template: "nope", to: "a@b.com" }, token: KEY })).status, 400);
  assert.equal((await call(handler, "GET", "/unsubscribe?p=callforme&e=x&s=y")).status, 400);
});
