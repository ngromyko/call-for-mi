import { test, expect, LIVE_HOST_URL, asSignedIn, isMobileProject, newCallDialog, openAccount, openHome, openNewCall } from "./fixtures.js";

// A visitor from an ad, without an account: sees that the first call is free, and gets to sign-up in one tap.
// Nothing here creates an account: the sign-up window is only opened and looked at.

const signUpWindow = page => page.locator("dialog[open]").filter({ has: page.getByLabel("Username") });
const tryFree = page => page.locator("[data-try-free]").filter({ visible: true });

test.describe("Guest start screen", () => {
  test("says the first call is free, for how long, and the price after it", async ({ page }) => {
    await openHome(page);
    const badge = page.locator(".free-badge").filter({ visible: true });
    await expect(badge).toHaveText(/First call free$/);
    await expect(badge).toBeInViewport();
    await expect(tryFree(page)).toBeInViewport();
    const terms = page.locator(".free-terms").filter({ visible: true });
    await expect(terms).toContainText("Up to 3 minutes, to any country");
    await expect(terms).not.toContainText("card");
    await expect(terms).toContainText("$0.35 per minute");
    // No sum of money is given away any more: one call is.
    await expect(terms).not.toContainText("$1.00");
  });

  test("Try it free opens one sign-in window: one-tap sign-ins first, the form on Log in so saved passwords fill in", async ({ page }) => {
    await openHome(page);
    await tryFree(page).click();

    const signUp = signUpWindow(page);
    await expect(signUp).toBeVisible();
    // No tabs: the form starts on Log in (current-password), and a link switches it to a new account.
    await expect(signUp.getByRole("tab")).toHaveCount(0);
    await expect(signUp.getByLabel("Password")).toHaveAttribute("autocomplete", "current-password");
    await expect(signUp.getByRole("button", { name: "Log in", exact: true }).first()).toBeVisible();
    await expect(signUp.getByRole("heading", { name: "First call free" })).toBeVisible();
    // Which sign-ins give the free call is said in so many words.
    await expect(signUp.locator(".modal-header p")).toContainText(/Google, Facebook,? or Telegram/);
    await expect(signUp.locator(".modal-header p")).toContainText("up to 3 minutes, to any country");
    await expect(signUp.locator(".modal-header p")).not.toContainText("card");

    const google = await signUp.getByRole("button", { name: "Sign in with Google" }).boundingBox();
    const username = await signUp.getByLabel("Username").boundingBox();
    expect(google.y + google.height).toBeLessThanOrEqual(username.y);
    await expect(signUp.getByRole("button", { name: /Facebook/ })).toBeVisible();
    await expect(signUp.getByRole("button", { name: /Telegram/ })).toBeVisible();

    // "Create one" turns the form into sign-up; "Log in" turns it back.
    await signUp.getByRole("button", { name: "Create one" }).click();
    await expect(signUp.getByRole("button", { name: "Create account", exact: true })).toBeVisible();
    await expect(signUp.getByLabel("Password")).toHaveAttribute("autocomplete", "new-password");
    await signUp.locator(".auth-mode-toggle").getByRole("button", { name: "Log in" }).click();
    await expect(signUp.getByLabel("Password")).toHaveAttribute("autocomplete", "current-password");

    // Closed without signing up: back on the start screen, no form opens by itself.
    await signUp.getByRole("button", { name: "Close" }).click();
    await expect(signUp).toBeHidden();
    await expect(newCallDialog(page)).toBeHidden();
    await expect(tryFree(page)).toBeVisible();
  });

  test.describe("a device that has signed in before", () => {
    test.use({ appStorage: { "cfm-known-user": "1" } });

    test("opens sign-in on Log in, without the free-call pitch, from Account and from Try it free", async ({ page }) => {
      await openHome(page);
      await page.locator(".mobile-nav .mobile-nav-button").last().click();
      await page.locator(".acct .acct-profile").getByRole("button").click();
      const window = signUpWindow(page);
      await expect(window.getByLabel("Password")).toHaveAttribute("autocomplete", "current-password");
      await expect(window.getByRole("heading", { name: "First call free" })).toHaveCount(0);
      await window.getByRole("button", { name: "Close" }).click();
      await expect(window).toBeHidden();

      await page.locator(".mobile-nav .mobile-nav-button").first().click();
      await tryFree(page).click();
      await expect(window.getByLabel("Password")).toHaveAttribute("autocomplete", "current-password");
    });
  });

  test.describe("when the free call is switched off on the server", () => {
    test.use({ configPatch: { freeCallSeconds: 0 } });

    test("nothing free is promised anywhere", async ({ page }) => {
      const dialog = await openNewCall(page);
      await expect(dialog.locator(".guest-call-note")).toHaveText(/Sign in to make the call\.$/);
      await expect(dialog.locator(".call-price-note")).toHaveText(/\$0\.35 per minute of the call$/);
      await expect(page.locator(".free-badge, .free-terms, [data-try-free]")).toHaveCount(0);
      await expect(page.locator("body")).not.toContainText("First call free");
    });
  });

  test.describe("when only username sign-up is on", () => {
    test.use({ configPatch: { googleAuth: { enabled: false }, facebookAuth: { enabled: false }, telegramAuth: { enabled: false } } });

    test("nothing free is promised: that account gets no gift", async ({ page }) => {
      await openHome(page);
      await expect(page.locator(".free-badge, .free-terms, [data-try-free]")).toHaveCount(0);
    });
  });
});

test.describe("Guest New call form", () => {
  test("shows the free call above the button, in sight without scrolling, and the price after it", async ({ page }) => {
    const dialog = await openNewCall(page);
    const note = dialog.locator(".guest-call-note");
    await expect(note).toHaveText(/First call free: up to 3 minutes\.$/);
    await expect(note).toBeInViewport();
    await expect(dialog.getByRole("button", { name: "Sign in and call" })).toBeInViewport();
    await expect(dialog.locator(".call-price-note")).toHaveText(/Then \$0\.35 per minute of the call$/);
  });

  test("a dearer country is free too, with its own price after the free minutes", async ({ page }) => {
    const dialog = await openNewCall(page);
    for (const [number, price] of [["+380501234567", /Then \$1\.00 per minute of the call$/], ["+74951234567", /Then \$1\.05 per minute of the call$/]]) {
      await dialog.getByLabel("Where to call").fill(number);
      await expect(dialog.locator(".guest-call-note")).toContainText("First call free: up to 3 minutes");
      await expect(dialog.locator(".call-price-note")).toHaveText(price);
    }
  });

  test("an empty Sign in and call opens sign-up instead of errors, and closing it brings the form back", async ({ page }) => {
    const dialog = await openNewCall(page);
    await dialog.getByRole("button", { name: "Sign in and call" }).click();

    const signUp = signUpWindow(page);
    await expect(signUp).toBeVisible();
    await expect(signUp.getByRole("heading", { name: "First call free" })).toBeVisible();
    await expect(dialog).toBeHidden();

    await signUp.getByRole("button", { name: "Close" }).click();
    const form = newCallDialog(page);
    await expect(form).toBeVisible();
    await expect(form.locator(".field-error").filter({ hasText: /\S/ })).toHaveCount(0);
    await expect(form.getByLabel("Where to call")).toHaveValue("");
  });

  test("a half-filled form still says what is missing", async ({ page }) => {
    const dialog = await openNewCall(page);
    await dialog.getByLabel("Where to call").fill("+48221234567");
    await dialog.getByRole("button", { name: "Sign in and call" }).click();
    await expect(dialog.locator(".field-error").filter({ hasText: /\S/ })).toHaveCount(1);
    await expect(signUpWindow(page)).toBeHidden();
  });
});

// Someone who has signed up and not called yet. The account is answered from memory (asSignedIn): nobody signs in.
test.describe("Free first call of a new account", () => {
  test("New call says this call is free and lets it start with nothing on the balance", async ({ page }) => {
    await asSignedIn(page, { balance: 0, freeCallSeconds: 180 });
    const dialog = await openNewCall(page);
    const note = dialog.locator(".guest-call-note");
    await expect(note).toHaveText(/This call is free: up to 3 minutes\.$/);
    await expect(note).toBeInViewport();
    // The button calls; it does not send an empty balance to the top-up.
    await expect(dialog.locator(".modal-actions button[type=submit]")).toHaveText(/Call for me$/);
    await expect(dialog.locator(".modal-actions").getByRole("button", { name: /Top up/ })).toHaveCount(0);
    // With nothing on the balance the call stops at 3:00: said before it starts, with the price to go on.
    await expect(dialog.locator(".call-price-note")).toContainText("ends by itself after 3 minutes");
    await expect(dialog.locator(".call-price-note")).toContainText("$0.35 per minute");

    // Free to a dearer country too.
    await dialog.getByLabel("Where to call").fill("+74951234567");
    await expect(note).toHaveText(/This call is free: up to 3 minutes\.$/);
    await expect(dialog.locator(".call-price-note")).toContainText("$1.05 per minute");
  });

  test("with money on the balance the call goes on after the free minutes, at the usual price", async ({ page }) => {
    await asSignedIn(page, { balance: 5, freeCallSeconds: 180 });
    const dialog = await openNewCall(page);
    await expect(dialog.locator(".guest-call-note")).toHaveText(/This call is free: up to 3 minutes\.$/);
    await expect(dialog.locator(".call-price-note")).toHaveText(/Then \$0\.35 per minute of the call$/);
  });

  test("once it is used, an empty balance leads to the top-up as before", async ({ page }) => {
    await asSignedIn(page, { balance: 0, freeCallSeconds: 0 });
    const dialog = await openNewCall(page);
    await expect(dialog.locator(".guest-call-note")).toHaveCount(0);
    await expect(dialog.locator(".modal-actions button[type=submit]")).toHaveCount(0);
    await expect(dialog.locator(".modal-actions .primary-button")).toBeVisible();
    await expect(dialog.locator(".call-price-note")).toHaveText(/\$0\.35 per minute of the call$/);
  });

  test("Account says the first call is free under a zero balance", async ({ page }) => {
    await asSignedIn(page, { balance: 0, freeCallSeconds: 180 });
    await openAccount(page);
    await expect(page.locator(".acct-balance .free-note")).toHaveText(/First call free: up to 3 minutes$/);
  });
});

// The notice asks about ad cookies on the live host name only; the test browser resolves that name to the
// local server (playwright.config.js), and everything outside it is stopped and listed.
test.describe("Cookie notice", () => {
  for (const appLocale of ["ru", "de"]) {
    for (const height of [664, 844]) {
      test.describe(`${appLocale}, ${height}px high`, () => {
        test.use({ appLocale });

        test("is a slim bar that leaves the main button and the menu free", async ({ page, baseURL }, testInfo) => {
          test.skip(!/^http:\/\/(localhost|127\.0\.0\.1)[:/]/.test(baseURL), "needs the local server");
          const phone = isMobileProject(testInfo);
          if (phone) await page.setViewportSize({ width: 390, height });
          else test.skip(height !== 844, "one desktop size is enough");

          const outside = [];
          await page.route(url => !["callforme.xyz", "fonts.googleapis.com", "fonts.gstatic.com"].includes(url.hostname), route => {
            outside.push(new URL(route.request().url()).hostname);
            return route.abort();
          });

          await page.goto(LIVE_HOST_URL);
          const notice = page.locator(".cookie-consent");
          await expect(notice).toBeVisible();
          await expect(tryFree(page)).toBeVisible();
          // The notice slides in: measure once it has stopped.
          await notice.evaluate(node => Promise.all(node.getAnimations().map(animation => animation.finished)));

          const box = await notice.boundingBox();
          const button = await tryFree(page).boundingBox();
          const [decline, allow] = await Promise.all(
            [0, 1].map(index => notice.getByRole("button").nth(index).boundingBox()));

          expect(box.height, "a bar, not a card").toBeLessThanOrEqual(96);
          expect(Math.abs(decline.width - allow.width), "both answers the same width").toBeLessThanOrEqual(1);
          expect(Math.abs(decline.height - allow.height), "both answers the same height").toBeLessThanOrEqual(1);
          expect(Math.abs(decline.y - allow.y), "both answers on one line").toBeLessThanOrEqual(1);

          const overlaps = (a, b) => a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height;
          expect(overlaps(box, button), "the notice covers the main button").toBe(false);
          if (phone) {
            const nav = await page.locator(".mobile-nav").boundingBox();
            expect(button.y + button.height, "main button above the notice").toBeLessThanOrEqual(box.y);
            expect(box.y + box.height, "notice above the menu").toBeLessThanOrEqual(nav.y);
            expect(button.y + button.height, "main button above the menu").toBeLessThanOrEqual(nav.y);
          }

          // Before an answer nothing of Meta's is fetched (the pixel waits for consent), and the notice stays.
          expect(outside.filter(host => /facebook/.test(host))).toEqual([]);
          await expect(notice).toBeVisible();
        });
      });
    }
  }
});
