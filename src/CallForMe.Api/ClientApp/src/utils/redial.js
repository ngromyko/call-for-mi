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
