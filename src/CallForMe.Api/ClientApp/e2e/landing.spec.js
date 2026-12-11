import { test, expect, DRAFT_KEY, LIVE_HOST_URL, endsWith, newCallDialog } from "./fixtures.js";

// The landing page at /welcome, where "/" sends a new visitor, and the way from its form into the app.

const signUpWindow = page => page.locator("dialog[open]").filter({ has: page.getByLabel(/Username|Логин|Имя пользователя/) });
const TASK = "Запиши меня к врачу на этой неделе";

test.use({ appCookie: false, appLocale: null });

test.describe("Landing page", () => {
  test("opens for a new visitor and speaks the language in the link", async ({ page, countedSteps }) => {
    await page.goto("/?lang=ru&utm_source=ig");
    await expect(page.locator("h1")).toHaveText(/Позвоним за\s+вас/);
    await expect(page.locator("#task")).toBeVisible();
    await page.locator("#langs").selectOption("uk");
    await expect(page.locator("h1")).toHaveText(/Зателефонуємо за\s+вас/);
    await expect(page.locator('.more[data-more="uk"]')).toBeVisible();
    await expect(page.locator('.more[data-more="ru"]')).toBeHidden();
    expect(new URL(page.url()).pathname).toBe("/welcome");
    expect(new URL(page.url()).searchParams.get("utm_source")).toBe("ig");
    expect(page.url()).not.toContain("home=");
    expect(countedSteps).toEqual(["landing_open"]);
  });

  test("a task without a number opens the filled call form in the same language", async ({ page, countedSteps }) => {
    await page.goto("/?lang=ru&utm_source=ig&utm_campaign=pl");
    await page.locator("#task").fill(TASK);
    await page.locator("#start button[type=submit]").click();
    const dialog = newCallDialog(page);
    await expect(dialog).toBeVisible();
    await expect(dialog.locator('[name="prompt"]')).toHaveValue(TASK);
    await expect(page.locator("html")).toHaveAttribute("lang", "ru");
    expect(countedSteps).toEqual(["landing_open", "landing_start", "landing_send", "app_open"]);
  });

  test("a task with a number goes straight to sign-in; closing it shows the filled form", async ({ page }) => {
    await page.goto("/?lang=ru");
    await page.locator("#task").fill(TASK);
    await page.locator("#tel").fill("+48 123 456 789");
    await page.locator("#start button[type=submit]").click();
    const signIn = signUpWindow(page);
    await expect(signIn).toBeVisible();
    await signIn.getByRole("button", { name: "Закрыть" }).first().click();
    const dialog = newCallDialog(page);
    await expect(dialog.locator('[name="prompt"]')).toHaveValue(TASK);
    await expect(dialog.locator('[name="phoneNumber"]')).toHaveValue("+48 123 456 789");
  });

  test("Back from the call form returns to the landing page; its close button stays in the app", async ({ page }) => {
    await page.addInitScript(() => localStorage.setItem("callforme_selected_view", "account")); // they were on another screen before
    await page.goto("/?lang=ru");
    const start = async () => {
      await page.locator("#task").fill(TASK);
      await page.locator("#start button[type=submit]").click();
      await expect(newCallDialog(page)).toBeVisible();
      await page.waitForTimeout(300);
    };
    await start();
    await page.goBack();
    await expect(page.locator("#task")).toBeVisible();
    expect(new URL(page.url()).pathname).toBe("/welcome");

    await start();
    await newCallDialog(page).getByRole("button", { name: "Закрыть" }).first().click();
    await expect(newCallDialog(page)).toBeHidden();
    await page.waitForTimeout(700);
    await expect(page.locator("#root .app-shell")).toBeVisible();
    // A form opened in the app itself closes on Back, as before; the next Back leads to the landing page.
    await page.getByRole("button", { name: endsWith("Новый звонок") }).filter({ visible: true }).first().click();
    await expect(newCallDialog(page)).toBeVisible();
    await page.waitForTimeout(300);
    await page.goBack();
    await expect(newCallDialog(page)).toBeHidden();
    await expect(page.locator("#root .app-shell")).toBeVisible();
    await page.goBack();
    await expect(page.locator("#task")).toBeVisible();
  });

  test("Back from sign-in opened by the landing page returns there", async ({ page }) => {
    await page.goto("/?lang=ru");
    await page.locator('[data-app="signin"]').click();
    await expect(signUpWindow(page)).toBeVisible();
    await page.waitForTimeout(300);
    await page.goBack();
    await expect(page.locator("#task")).toBeVisible();
  });

  test("an empty task stays on the page with a hint", async ({ page }) => {
    await page.goto("/?lang=en");
    await page.locator("#start button[type=submit]").click();
    await expect(page.locator("#task-err")).toBeVisible();
    expect(new URL(page.url()).search).toBe("?lang=en");
  });

  test("a reload in the app stays in the app", async ({ page }) => {
    await page.goto("/?lang=en");
    await page.locator("summary", { hasText: "many places" }).click();
    await page.locator('[data-app="app"]').click();
    const newCall = page.getByRole("button", { name: endsWith("New call") }).filter({ visible: true }).first();
    await expect(newCall).toBeVisible();
    await page.reload();
    await expect(newCall).toBeVisible();
  });

  test("Find places and Sign in lead to the sign-in window", async ({ page, countedSteps }) => {
    await page.goto("/?lang=ru");
    await page.locator('[data-app="find"]').click();
    await expect(signUpWindow(page)).toBeVisible();
    expect(await page.evaluate(() => sessionStorage.getItem("cfm-call-after-signup"))).toBe("batch");
    expect(countedSteps).toContain("landing_find");
    await page.context().clearCookies();
    await page.goto("/?lang=ru");
    await page.locator('[data-app="signin"]').click();
    await expect(signUpWindow(page)).toBeVisible();
  });

  test("a task carried after # by an in-app browser is taken and leaves the address", async ({ page }) => {
    const draft = encodeURIComponent(JSON.stringify({ phoneNumber: "+48123456789", prompt: TASK }));
    await page.goto(`/?signin=1&lang=ru#draft=${draft}`);
    await expect(signUpWindow(page)).toBeVisible();
    expect(page.url()).not.toContain("draft");
    expect(await page.evaluate(key => JSON.parse(localStorage.getItem(key)).form.prompt, DRAFT_KEY)).toBe(TASK);
  });

  test("the examples follow the scroll: lines come in one by one, wait when it stops, and nothing jumps", async ({ page }) => {
    await page.goto("/welcome?lang=ru");
    const height = () => page.evaluate(() => document.documentElement.scrollHeight);
    const seen = id => page.locator(`${id} .line:visible`).evaluateAll(nodes => nodes.map(node => Number(getComputedStyle(node).opacity)));
    const before = await height();
    for (const id of ["#call", "#finder"]) {
      // The block's first line in the middle of the screen: the first ones are there, the last is not yet.
      await page.locator(`${id} .line:visible`).first().evaluate(node => window.scrollTo({ top: window.scrollY + node.getBoundingClientRect().top - innerHeight / 2, behavior: "instant" }));
      await page.waitForTimeout(400);
      const halfway = await seen(id);
      expect(halfway[0]).toBe(1);
      expect(halfway.at(-1)).toBeLessThan(1);
      await page.waitForTimeout(700);
      expect(await seen(id)).toEqual(halfway);
      await page.locator(`${id} .line:visible`).last().evaluate(node => window.scrollTo({ top: window.scrollY + node.getBoundingClientRect().top - innerHeight / 2, behavior: "instant" }));
      await expect.poll(async () => Math.min(...await seen(id))).toBe(1);
    }
    expect(await height()).toBe(before);
  });

  test.describe("in the installed app", () => {
    test.beforeEach(async ({ page }) => {
      await page.addInitScript(() => {
        const real = window.matchMedia.bind(window);
        window.matchMedia = query => (/standalone/.test(query) ? Object.assign(new EventTarget(), { matches: true, media: query, addListener() {}, removeListener() {} }) : real(query));
      });
    });

    test("a link to /welcome opens the landing page, the app's own start opens the app", async ({ page }) => {
      await page.goto("/welcome?lang=ru");
      await expect(page.locator("#task")).toBeVisible();
      await page.goto("/");
      await expect(page.locator("#root .app-shell")).toBeVisible();
      expect(new URL(page.url()).search).toBe("");
    });
  });

  test.describe("in Berlin", () => {
    test.use({ timezoneId: "Europe/Berlin" });

    test("the price of a minute is in the visitor's money, never in credits", async ({ page }) => {
      await page.goto("/welcome?lang=ru");
      await expect(page.locator("#minute")).toHaveText(/^0,\d\d\s€$/);
      await page.locator("#langs").selectOption("en");
      await expect(page.locator("#minute")).toHaveText(/^€0\.\d\d$/);
      expect(await page.locator("body").innerText()).not.toMatch(/credit/i);
    });
  });

  test("an invite link is remembered", async ({ page }) => {
    await page.goto("/?invite=abcd12");
    await expect(page.locator("#task")).toBeVisible();
    await expect.poll(async () => (await page.context().cookies()).find(cookie => cookie.name === "cfm_ref")?.value).toBe("ABCD12");
  });

  test("Telegram's Mini App goes on to the app; /welcome opens for those who know the app too", async ({ page }) => {
    await page.goto("/#tgWebAppData=x&tgWebAppVersion=8.0&tgWebAppPlatform=web");
    await expect(page.locator("#root .app-shell")).toBeVisible();
    await page.evaluate(() => { sessionStorage.clear(); localStorage.setItem("cfm-known-user", "1"); });
    await page.goto("/?utm_source=ig");
    await expect(page.locator("#root .app-shell")).toBeVisible();
    await page.goto("/welcome");
    await expect(page.locator("#task")).toBeVisible();
  });

  test("asks about cookies only after scrolling, and the answer closes it", async ({ page }) => {
    await page.route(/googletagmanager|facebook/, route => route.abort());
    await page.route("**/api/ads/consent", route => route.fulfill({ status: 204 }));
    await page.goto(`${LIVE_HOST_URL}?lang=ru`);
    await expect(page.locator("#task")).toBeVisible();
    await expect(page.locator("#consent")).toBeHidden();
    await page.evaluate(() => window.scrollTo(0, 900));
    await expect(page.locator("#consent")).toBeVisible();
    await page.locator("#consent [data-no]").click();
    await expect(page.locator("#consent")).toBeHidden();
  });

  test("nothing sticks out sideways, the main button is on the first phone screen", async ({ page }, testInfo) => {
    for (const lang of ["ru", "uk", "be", "en"]) {
      await page.goto(`/?lang=${lang}&to=pl`);
      expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(0);
      if (testInfo.project.name === "mobile") await expect(page.locator("#start button[type=submit]")).toBeInViewport({ ratio: 1 });
    }
  });
});

test.describe("Account page", () => {
  test.use({ appCookie: true, appLocale: "en" });

  test("ends with the terms and the privacy policy", async ({ page }) => {
    await page.goto("/");
    await page.locator(".mobile-nav").getByRole("button", { name: endsWith("Account") }).click();
    await expect(page.locator(".acct > *:not(dialog)").last()).toHaveClass("acct-legal");
    await expect(page.getByRole("link", { name: "Terms of use" })).toHaveAttribute("href", "/terms/");
    await expect(page.getByRole("link", { name: "Privacy policy" })).toHaveAttribute("href", "/privacy/");
  });
});
