import { createHmac, timingSafeEqual } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { dirname } from "node:path";

// Unsubscribe links are signed, so nobody can unsubscribe someone else by guessing a URL:
//   <publicUrl>/unsubscribe?p=<project>&e=<base64url email>&s=<hmac>
export function unsubscribeUrl(publicUrl, secret, projectId, email) {
  const e = Buffer.from(normalizeEmail(email)).toString("base64url");
  const s = sign(secret, projectId, e);
  return `${publicUrl.replace(/\/+$/, "")}/unsubscribe?p=${encodeURIComponent(projectId)}&e=${e}&s=${s}`;
}

// Returns { projectId, email } when the link is genuine, otherwise null.
export function verifyUnsubscribe(secret, query) {
  const projectId = query.get("p") ?? "";
  const e = query.get("e") ?? "";
  const s = query.get("s") ?? "";
  if (!projectId || !e || !s) return null;
  const expected = Buffer.from(sign(secret, projectId, e));
  const given = Buffer.from(s);
  if (expected.length !== given.length || !timingSafeEqual(expected, given)) return null;
  return { projectId, email: Buffer.from(e, "base64url").toString("utf8") };
}

function sign(secret, projectId, encodedEmail) {
  return createHmac("sha256", secret).update(`${projectId}\n${encodedEmail}`).digest("base64url").slice(0, 32);
}

export function normalizeEmail(email) {
  return String(email ?? "").trim().toLowerCase();
}

// Addresses that unsubscribed, per project, in one small JSON file (fine for portfolio volumes).
export class SuppressionList {
  constructor(file) {
    this.file = file;
    this.data = existsSync(file) ? JSON.parse(readFileSync(file, "utf8")) : {};
  }

  has(projectId, email) {
    return Boolean(this.data[projectId]?.[normalizeEmail(email)]);
  }

  add(projectId, email) {
    const project = (this.data[projectId] ??= {});
    project[normalizeEmail(email)] = new Date().toISOString();
    this.save();
  }

  save() {
    mkdirSync(dirname(this.file), { recursive: true });
    const temp = `${this.file}.tmp`;
    writeFileSync(temp, JSON.stringify(this.data, null, 2));
    renameSync(temp, this.file);
  }
}
