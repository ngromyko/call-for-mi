import { test, expect, CURRENCY_KEY, DRAFT_KEY, isPhone, newCallDialog, openNewCall, openSampleCall } from "./fixtures.js";

test.describe("Corrupt saved data does not break the app", () => {
  // Each is written to localStorage before the app starts. "now" is replaced with the current time in the
  // browser, so the draft is fresh and really goes into the form rather than being dropped as too old.
  const drafts = {
    "not JSON": "{oops",
    "a bare string": JSON.stringify("hello"),
    "an array": "[1,2,3]",
    "form of the wrong shape": '{"at":"now","form":{"phoneNumber":12345,"prompt":null}}',
    "form as an array": '{"at":"now","form":["+48", "goal"]}',
    "fields as objects": '{"at":"now","form":{"phoneNumber":{"x":1},"prompt":["a"],"userLanguage":5,"language":{},"autoPilot":"yes"}}'
  };

  for (const [name, draft] of Object.entries(drafts)) {
    test(`draft: ${name}`, async ({ page }) => {
      const errors = [];
      page.on("pageerror", error => errors.push(error.message));
      await page.addInitScript(({ key, value }) => {
        if (sessionStorage.getItem("__e2e_draft")) return;
        sessionStorage.setItem("__e2e_draft", "1");
        localStorage.setItem(key, value.replace('"now"', String(Date.now())));
      }, { key: DRAFT_KEY, value: draft });

      // The draft is read when the form opens.
      const dialog = await openNewCall(page);
      const phone = dialog.getByLabel("Where to call");
      const goal = dialog.getByLabel("What should we find out or do?");
      await expect(phone).toHaveValue("");
      await expect(goal).toHaveValue("");
      await phone.fill("+48221234567");
      await goal.fill("Ask about opening hours tomorrow");
      await expect(dialog.getByRole("button", { name: "Sign in and call" })).toBeEnabled();
      expect(errors).toEqual([]);
    });
  }

  test("a well-formed draft is put back into the form", async ({ page }) => {
    await page.addInitScript(key => {
      if (sessionStorage.getItem("__e2e_draft")) return;
      sessionStorage.setItem("__e2e_draft", "1");
      localStorage.setItem(key, JSON.stringify({ at: Date.now(), form: { phoneNumber: "+48221234567", prompt: "Ask about opening hours" } }));
    }, DRAFT_KEY);
    const dialog = await openNewCall(page);
    await expect(dialog.getByLabel("Where to call")).toHaveValue("+48221234567");
    await expect(dialog.getByLabel("What should we find out or do?")).toHaveValue("Ask about opening hours");
  });

  for (const value of ["XYZ", "{bad json", "", "null", "eur"]) {
    test.describe(`currency ${JSON.stringify(value)}`, () => {
      test.use({ appStorage: { [CURRENCY_KEY]: value } });

      test("falls back to the automatic currency", async ({ page }) => {
        const errors = [];
        page.on("pageerror", error => errors.push(error.message));
        // The test browser's time zone is UTC: automatic means dollars.
        const header = await openSampleCall(page);
        await expect(header.locator(".call-cost")).toHaveText(/(^|[^\d.,])\$0\.44$/);
        const dialog = await openNewCallFromHere(page);
        await expect(dialog.locator(".call-price-note")).toContainText("$0.35");
        expect(errors).toEqual([]);
      });
    });
  }
});

// The sample call is open; on a phone go back to the list first, where the New call button is.
async function openNewCallFromHere(page) {
  if (isPhone(page)) await page.locator(".call-header").filter({ visible: true }).getByRole("button", { name: "Call history" }).click();
  await page.getByRole("button", { name: /(^|\s)New call$/ }).filter({ visible: true }).first().click();
  const dialog = newCallDialog(page);
  await expect(dialog).toBeVisible();
  return dialog;
}

test("Sample call shows the Polish side with its diacritics", async ({ page }) => {
  await openSampleCall(page);
  const conversation = page.locator("main");
  await expect(conversation.getByText("Witamy w przychodni. Aby umówić wizytę, wybierz jeden.")).toBeVisible();
  await expect(conversation.getByText(/umówić wizytę/)).toBeVisible();
  await expect(conversation.getByText(/Dzień dobry/)).toBeVisible();
});

test.describe("Console", () => {
  // The real server answers, nothing mocked: this is what a visitor's browser sees.
  test.use({ mockApi: false });

  test("no errors on the guest home page", async ({ page }) => {
    // Justified exceptions, each matched on the failing URL:
    // - /api/demo-call answers 404 on a server that has not recorded the sample call in this language (it needs
    //   Gemini Live and is made once per language); the app then shows the written sample. Chrome logs any 404
    //   fetch as a console error, which the app cannot prevent.
    const allowed = [
      { url: /\/api\/demo-call\?/, text: /status of 404/ }
    ];
    const errors = [];
    page.on("console", message => {
      if (message.type() !== "error") return;
      const url = message.location()?.url || "";
      if (allowed.some(rule => rule.url.test(url) && rule.text.test(message.text()))) return;
      errors.push(`${message.text()} (${url})`);
    });
    page.on("pageerror", error => errors.push(`pageerror: ${error.message}`));

    await page.goto("/");
    await expect(page.getByRole("button", { name: /(^|\s)New call$/ }).filter({ visible: true }).first()).toBeVisible();
    await expect(page.locator(".sidebar").getByText("Sample call", { exact: true })).toBeVisible();
    await page.waitForLoadState("networkidle");
    expect(errors).toEqual([]);
  });
});
