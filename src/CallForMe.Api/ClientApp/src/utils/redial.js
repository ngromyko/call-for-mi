// "Call again": the finished call whose number and goal should prefill the next new-call form.
let pending = null;

export function setRedial(call) {
  pending = call
    ? {
      phoneNumber: call.phoneNumber || "+",
      prompt: call.prompt || "",
      userLanguage: call.userLanguage || "ru-RU",
      // A language the call detected by itself is redialed as "auto", so it can switch again.
      language: call.languageByUser ? call.language || "auto" : "auto",
      autoPilot: call.autoPilot !== false
    }
    : null;
}

export function takeRedial() {
  const value = pending;
  pending = null;
  return value;
}

// An example from the home screen ("Call the bank"): only the goal is filled in, the number is the user's.
export function setPrefill(prompt) {
  pending = { phoneNumber: "", prompt, language: "auto", autoPilot: true };
}

// A guest's unfinished call: typed before signing in, kept on this device through the sign-in (which may leave the
// page for Google or Telegram), and put back into the form afterwards. Old drafts are dropped.
const DRAFT_KEY = "cfm-call-draft";
const DRAFT_TTL_MS = 2 * 60 * 60 * 1000;

export function saveDraft(form) {
  try {
    localStorage.setItem(DRAFT_KEY, JSON.stringify({ at: Date.now(), form }));
  } catch {
    // Private mode: the draft lives only as long as the form stays open.
  }
}

function readDraft() {
  try {
    const value = JSON.parse(localStorage.getItem(DRAFT_KEY) || "null");
    if (value?.form && Date.now() - Number(value.at || 0) < DRAFT_TTL_MS) {
      const form = cleanDraft(value.form);
      if (form) return form;
    }
    localStorage.removeItem(DRAFT_KEY);
  } catch {
    // Nothing usable.
  }
  return null;
}

// The draft goes straight into the form, which calls string methods on its fields: a stored value of the
// wrong shape (edited by hand, left by an older version) is dropped rather than allowed to break the page.
function cleanDraft(form) {
  if (typeof form !== "object" || Array.isArray(form)) return null;
  if (typeof form.phoneNumber !== "string" || typeof form.prompt !== "string") return null;
  const draft = { phoneNumber: form.phoneNumber, prompt: form.prompt };
  if (typeof form.userLanguage === "string" && form.userLanguage) draft.userLanguage = form.userLanguage;
  if (typeof form.language === "string" && form.language) draft.language = form.language;
  if (typeof form.autoPilot === "boolean") draft.autoPilot = form.autoPilot;
  return draft;
}

/** The waiting draft as text, for the address that carries it into another browser (address.js). */
export function readDraftText() {
  const form = readDraft();
  return form ? JSON.stringify(form) : "";
}

/** True when the waiting draft can be called as it is: the number and the task are both there. */
export function draftIsComplete() {
  const form = readDraft();
  return !!form && form.phoneNumber.replace(/\D/g, "").length >= 7 && form.prompt.trim().length >= 10;
}

export function hasDraft() {
  return readDraft() !== null;
}

export function takeDraft() {
  const form = readDraft();
  try {
    localStorage.removeItem(DRAFT_KEY);
  } catch {
    // Ignore.
  }
  return form;
}

// "Try it free" on the start screen: once the sign-up is done (it may leave the page for Google, Facebook or
// Telegram and come back), the new call form opens, as it does for a typed draft; after "Find places" the search
// opens instead. Kept for this tab only.
const CALL_AFTER_SIGN_UP_KEY = "cfm-call-after-signup";

/** mode: "single" (one number), "batch" (find places) or false. */
export function setCallAfterSignUp(mode) {
  try {
    if (mode) sessionStorage.setItem(CALL_AFTER_SIGN_UP_KEY, mode);
    else sessionStorage.removeItem(CALL_AFTER_SIGN_UP_KEY);
  } catch {
    // Private mode: the form simply does not open by itself.
  }
}

/** "single", "batch" or "" when nothing waits. */
export function wantsCallAfterSignUp() {
  try {
    return sessionStorage.getItem(CALL_AFTER_SIGN_UP_KEY) || "";
  } catch {
    return "";
  }
}
