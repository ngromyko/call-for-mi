import { test, expect, newCallButton, newCallDialog, openNewCall } from "./fixtures.js";

const PHONE = "+48221234567";
const GOAL = "Ask whether there is a free table for two tonight";

test.describe("Guest New call form", () => {
  test("Sign in and call keeps the form, and Back then closes it", async ({ page }) => {
    const dialog = await openNewCall(page);
    await dialog.getByLabel("Where to call").fill(PHONE);
    await dialog.getByLabel("What should we find out or do?").fill(GOAL);

    const submit = dialog.getByRole("button", { name: "Sign in and call" });
    await expect(submit).toBeVisible();
    // Signing in comes first, and a new account gets its first call free.
    await expect(dialog.locator(".guest-call-note")).toContainText("First call free");
    await submit.click();

    // Sign-in opens in place of the form: for a first-time visitor, on "New account".
    const signIn = page.locator("dialog[open]").filter({ has: page.getByRole("button", { name: "Create account", exact: true }) });
    await expect(signIn).toBeVisible();
    await expect(dialog).toBeHidden();

    // Closing sign-in brings the form back, filled in.
    await signIn.getByRole("button", { name: "Close" }).click();
    await expect(signIn).toBeHidden();
    const reopened = newCallDialog(page);
    await expect(reopened).toBeVisible();
    await expect(reopened.getByLabel("Where to call")).toHaveValue(PHONE);
    await expect(reopened.getByLabel("What should we find out or do?")).toHaveValue(GOAL);

    // The browser's Back closes the form instead of being stuck on it.
    const origin = new URL(page.url()).origin;
    await page.goBack();
    await expect(reopened).toBeHidden();
    expect(new URL(page.url()).origin).toBe(origin);
    await expect(newCallButton(page)).toBeVisible();
  });

  test("Translate for me into survives Cancel and reopen", async ({ page }) => {
    let dialog = await openNewCall(page);
    const select = () => newCallDialog(page).getByLabel("Translate for me into");
    // Something other than the default for an English site.
    const picked = await select().inputValue() === "pl-PL" ? "Deutsch" : "Polski";
    await select().selectOption({ label: picked });
    const value = await select().inputValue();

    // Phones have no Cancel button (the window's close button and Back do that); desktop has both.
    const phone = page.viewportSize().width <= 780;
    await dialog.getByRole("button", { name: phone ? "Close" : "Cancel", exact: true }).click();
    await expect(dialog).toBeHidden();

    await newCallButton(page).click();
    dialog = newCallDialog(page);
    await expect(dialog).toBeVisible();
    await expect(select()).toHaveValue(value);
  });

  test("Language selects sit side by side when wide, stacked under 420px", async ({ page }) => {
    const dialog = await openNewCall(page);
    const remote = dialog.getByLabel("Language to speak");
    const mine = dialog.getByLabel("Translate for me into");

    const layout = async () => {
      const a = await remote.boundingBox();
      const b = await mine.boundingBox();
      return { a, b };
    };

    const width = page.viewportSize().width;
    if (width >= 420) {
      await expect.poll(async () => {
        const { a, b } = await layout();
        return Math.abs(a.y - b.y) < 2 && b.x >= a.x + a.width;
      }, { message: "side by side: same row, the second to the right" }).toBe(true);
    }

    // Narrower than 420px: one under the other, each the full row.
    await page.setViewportSize({ width: 400, height: 844 });
    await expect.poll(async () => {
      const { a, b } = await layout();
      return b.y >= a.y + a.height && Math.abs(a.x - b.x) < 2;
    }, { message: "stacked: the second below the first" }).toBe(true);
  });

  test("Files panel tells a guest to sign in and opens no file chooser", async ({ page }) => {
    // Count every way a file picker could be opened from script.
    await page.addInitScript(() => {
      window.__fileChooserOpens = 0;
      const click = HTMLInputElement.prototype.click;
      HTMLInputElement.prototype.click = function () {
        if (this.type === "file") window.__fileChooserOpens++;
        return click.call(this);
      };
      const showPicker = HTMLInputElement.prototype.showPicker;
      HTMLInputElement.prototype.showPicker = function () {
        if (this.type === "file") window.__fileChooserOpens++;
        return showPicker?.call(this);
      };
    });
    let chooserEvents = 0;
    page.on("filechooser", () => { chooserEvents++; });

    const dialog = await openNewCall(page);
    const drop = dialog.getByRole("button", { name: /Files for context/ });
    await expect(drop).toContainText("Sign in to attach files");
    await expect(drop).toHaveAttribute("aria-disabled", "true");

    // aria-disabled makes Playwright treat it as disabled; force sends the real click anyway, as a user's tap would.
    await drop.click({ force: true });
    await drop.press("Enter");
    await drop.press(" ");

    expect(await page.evaluate(() => window.__fileChooserOpens)).toBe(0);
    expect(chooserEvents).toBe(0);
    await expect(dialog).toBeVisible();
  });

  for (const typed of ["00380501234567", "+380501234567"]) {
    test(`Ukraine number typed as ${typed} shows the costs-more note`, async ({ page }) => {
      const dialog = await openNewCall(page);
      await dialog.getByLabel("Where to call").fill(typed);
      const note = dialog.locator(".pricier-note");
      await expect(note).toBeVisible();
      await expect(note).toContainText("Calls to Ukraine cost more");
    });
  }

  test("A Polish number shows no costs-more note", async ({ page }) => {
    const dialog = await openNewCall(page);
    await dialog.getByLabel("Where to call").fill(PHONE);
    await expect(dialog.getByLabel("Where to call")).toHaveValue(PHONE);
    await expect(dialog.locator(".pricier-note")).toHaveCount(0);
  });
});
