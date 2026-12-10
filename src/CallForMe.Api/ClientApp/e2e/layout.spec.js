import { test, expect, CURRENCY_KEY, isMobileProject, openAccount, openHome, openSampleCall } from "./fixtures.js";

const pageFitsWidth = page => page.evaluate(() => ({
  scrollWidth: document.documentElement.scrollWidth,
  innerWidth: window.innerWidth
}));

test.describe("Account page on a phone has no sideways scroll", () => {
  const variants = [
    { name: "en", appLocale: "en" },
    { name: "ru", appLocale: "ru" },
    { name: "de", appLocale: "de" },
    { name: "en with UAH", appLocale: "en", appStorage: { [CURRENCY_KEY]: "UAH" } },
    { name: "ru with UAH", appLocale: "ru", appStorage: { [CURRENCY_KEY]: "UAH" } }
  ];

  for (const { name, appLocale, appStorage = {} } of variants) {
    test.describe(name, () => {
      test.use({ appLocale, appStorage });

      test("fits the screen", async ({ page }, testInfo) => {
        test.skip(!isMobileProject(testInfo), "a phone layout check");
        await page.goto("/");
        // The Account tab is the last one of the bottom navigation, whatever the language.
        await page.locator(".mobile-nav .mobile-nav-button").last().click();
        await expect(page.locator(".acct .acct-select").first()).toBeVisible();
        // The invite card (amounts in money) is the widest content a guest sees: wait for it too.
        await expect(page.locator(".acct .invite-amount").first()).toBeVisible();
        await expect.poll(async () => {
          const { scrollWidth, innerWidth } = await pageFitsWidth(page);
          return scrollWidth - innerWidth;
        }, { message: "document wider than the screen by (px)" }).toBeLessThanOrEqual(0);
      });
    });
  }
});

test.describe("Sidebar buttons at 1024px are not clipped", () => {
  for (const appLocale of ["de", "pl"]) {
    test.describe(appLocale, () => {
      test.use({ appLocale });

      test("every button ends inside the sidebar", async ({ page }, testInfo) => {
        test.skip(isMobileProject(testInfo), "a desktop layout check");
        await page.setViewportSize({ width: 1024, height: 768 });
        await page.goto("/");
        const sidebar = page.locator("aside.sidebar");
        await expect(sidebar.locator(".new-call-button")).toBeVisible();
        await expect(page.locator(".mobile-nav")).toBeVisible();

        expect(await sidebar.getByRole("button").filter({ visible: true }).count()).toBeGreaterThan(4);
        await expect.poll(async () => page.evaluate(() => {
          const aside = document.querySelector("aside.sidebar").getBoundingClientRect();
          const buttons = [...document.querySelectorAll("aside.sidebar button, .mobile-nav button")]
            .filter(button => button.offsetParent !== null);
          return buttons
            .map(button => ({ text: button.innerText.replace(/\s+/g, " ").trim(), right: button.getBoundingClientRect().right }))
            .filter(button => button.right > aside.right + 0.5)
            .map(button => `${button.text}: right ${Math.round(button.right)} > sidebar ${Math.round(aside.right)}`);
        }), { message: "buttons sticking out of the sidebar" }).toEqual([]);
      });
    });
  }
});

test("Call header at 800px leaves the goal column room", async ({ page }, testInfo) => {
  test.skip(isMobileProject(testInfo), "a desktop layout check");
  await page.setViewportSize({ width: 800, height: 800 });
  const header = await openSampleCall(page);
  const goal = header.locator(".call-goal");
  await expect(goal).toContainText("Find a free appointment slot");
  await expect.poll(async () => (await goal.boundingBox()).width, { message: "goal column width (px)" }).toBeGreaterThan(100);
});

test("Home page has no sideways scroll", async ({ page }) => {
  await openHome(page);
  await expect.poll(async () => {
    const { scrollWidth, innerWidth } = await pageFitsWidth(page);
    return scrollWidth - innerWidth;
  }).toBeLessThanOrEqual(0);
});
