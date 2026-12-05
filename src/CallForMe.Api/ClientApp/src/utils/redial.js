// "Call again": the finished call whose number and goal should prefill the next new-call form.
let pending = null;

export function setRedial(call) {
  pending = call
    ? {
      phoneNumber: call.phoneNumber || "+",
      displayName: call.displayName || "",
      prompt: call.prompt || "",
      userLanguage: call.userLanguage || "ru-RU",
      language: call.language || "auto",
      autoPilot: call.autoPilot !== false
    }
    : null;
}

export function takeRedial() {
  const value = pending;
  pending = null;
  return value;
}
