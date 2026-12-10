import { test, expect, CURRENCY_KEY, openAccount, endsWith, openNewCall, showSampleCall } from "./fixtures.js";

// With the mocked rates (fixtures.js) and prices: the sample call (74 s at 0.35/min, billed per second and
// rounded up to the cent) costs 0.44 credits; a minute costs 0.35. Intl writes the code in English for PLN/UAH.
const cases = [
  { code: "EUR", cost: "€0.40", perMinute: "€0.32" },
  { code: "PLN", cost: "PLN 1.76", perMinute: "PLN 1.40" },
  { code: "UAH", cost: "UAH 17.60", perMinute: "UAH 14.00" },
  { code: "USD", cost: "$0.44", perMinute: "$0.35" }
];

// The whole sum at the end of the element's text (which starts with an icon's ligature name, e.g. "toll").
// Intl puts a no-break space between a currency code and the number.
const sum = text => new RegExp(`(^|[^\\d.,])${text.replace(/[.$]/g, "\\$&").replaceAll(" ", "\\s")}$`);

async function expectNoCredits(page) {
  const text = await page.locator("body").innerText();
  expect(text).not.toMatch(/credits?\b/i);
  expect(text).not.toMatch(/кредит/i);
  expect(text).not.toContain("грн..");
}

for (const { code, cost, perMinute } of cases) {
  test.describe(`Prices in ${code}`, () => {
    test.use({ appStorage: { [CURRENCY_KEY]: code } });

    test("sample call header and New call price use the currency", async ({ page }) => {
      const dialog = await openNewCall(page);
      await expect(dialog.locator(".call-price-note")).toHaveText(sum(`${perMinute} per minute of the call`));
      await expectNoCredits(page);
      await dialog.getByRole("button", { name: "Close", exact: true }).click();
      await expect(dialog).toBeHidden();

      const header = await showSampleCall(page);
      await expect(header.locator(".call-cost")).toHaveText(sum(cost));
      await expectNoCredits(page);
    });
  });
}

test.describe("Russian site with hryvnia", () => {
  test.use({ appLocale: "ru", appStorage: { [CURRENCY_KEY]: "UAH" } });

  test("no credits and no double dot after грн", async ({ page }) => {
    const dialog = await openNewCall(page, "Новый звонок");
    // The pricier note puts a sum before a full stop: "... вместо 14,00 грн. Связь ..." must not read "грн..".
    await dialog.getByLabel("Куда звоним").fill("+380501234567");
    await expect(dialog.locator(".pricier-note")).toContainText("грн");
    await expect(dialog.locator(".call-price-note")).toContainText("грн");
    await expectNoCredits(page);
    await dialog.getByRole("button", { name: "Закрыть", exact: true }).click();
    await expect(dialog).toBeHidden();

    const header = await showSampleCall(page, "Пример звонка");
    await expect(header.locator(".call-cost")).toContainText("грн");
    await expectNoCredits(page);
  });
});

test.describe("Account currency select", () => {
  test.use({ appStorage: { [CURRENCY_KEY]: "USD" } });

  test("changes the sums live", async ({ page }) => {
    await openAccount(page);
    // A guest's Account shows the invite bonuses (3 and 2 credits, mocked) in money.
    const amounts = page.locator(".acct .invite-amount");
    await expect(amounts.first()).toHaveText("$3.00");

    const select = page.locator(".acct").getByLabel("Show prices in");
    await select.selectOption("EUR");
    await expect(amounts.first()).toHaveText("€2.76");
    await select.selectOption("PLN");
    await expect(amounts.first()).toHaveText(sum("PLN 12.00"));
    await expect(page.locator(".acct")).not.toContainText("$");

    // Remembered, and used by the rest of the app without a reload.
    expect(await page.evaluate(key => localStorage.getItem(key), CURRENCY_KEY)).toBe("PLN");
    await page.locator(".mobile-nav").getByRole("button", { name: endsWith("Calls") }).click();
    const header = await showSampleCall(page);
    await expect(header.locator(".call-cost")).toHaveText(sum("PLN 1.76"));
  });
});
