import { test as base, expect } from "@playwright/test";

// Fixed exchange rates from dollars (credits), so the money on screen can be checked to the cent.
export const FX_RATES = { USD: 1, EUR: 0.92, PLN: 4, UAH: 40, GBP: 0.8, CZK: 25 };

// The prices the tests count with. The live server's own prices may change; these do not.
export const BASE_PRICE = 0.35;
export const UKRAINE_PRICE = 1;
// Three times the base price: the free first call goes there too.
export const RUSSIA_PRICE = 1.05;
// The free first call of a new account, in seconds.
export const FREE_CALL_SECONDS = 180;
// The live host name, which playwright.config.js points at the local server inside the test browser.
export const LIVE_HOST_URL = "http://callforme.xyz/";

export const LOCALE_KEY = "callforme_locale"; // src/i18n/I18nContext.jsx
export const CURRENCY_KEY = "cfm-currency"; // src/utils/money.js
export const DRAFT_KEY = "cfm-call-draft"; // src/utils/redial.js

// Read from the server once per worker, then served from memory: steadier than proxying each page's request.
let configPromise = null;
function testConfig(baseURL) {
  configPromise ??= fetch(new URL("/api/config", baseURL))
    .then(response => {
      if (!response.ok) throw new Error(`GET /api/config: ${response.status}`);
      return response.json();
    })
    .then(config => ({
      ...config,
      callPricePerMinute: BASE_PRICE,
      callPrices: [
        { country: "Ukraine", code: "UA", prefixes: ["+380"], perMinute: UKRAINE_PRICE },
        { country: "Russia", code: "RU", prefixes: ["+7"], perMinute: RUSSIA_PRICE }
      ],
      readyForRealCalls: true,
      stripePayments: { ...(config.stripePayments || {}), enabled: false },
      // As on the live site: a new Google, Facebook or Telegram account gets one free first call.
      // The ids are made up, and the three sign-in scripts are never fetched (see the page fixture).
      freeCallSeconds: FREE_CALL_SECONDS,
      welcomeCredits: 0,
      googleAuth: { enabled: true, clientId: "e2e-google" },
      facebookAuth: { enabled: true, appId: "e2e-facebook" },
      telegramAuth: { enabled: true, clientId: "1", redirect: true }
    }));
  return configPromise;
}

/**
 * Options per test (test.use or test.extend):
 * - appLocale: the site language written to localStorage before the app starts ("en" by default; null leaves it).
 * - appStorage: other localStorage entries to write before the app starts, raw strings.
 * - mockApi: false sends /api/fx, /api/config and /api/demo-call to the real server.
 * - appCookie: false makes it a first visit, which opens the landing page instead of the app.
 * - configPatch: fields laid over the mocked /api/config for this test (e.g. { freeCallSeconds: 0 }).
 *
 * Whatever the mocks, anything that is not a GET to the server's API is stopped and recorded in `blockedWrites`:
 * a guest test never creates a call, a payment or an account, even by mistake.
 */
export const test = base.extend({
  appLocale: ["en", { option: true }],
  appStorage: [{}, { option: true }],
  mockApi: [true, { option: true }],
  configPatch: [{}, { option: true }],
  appCookie: [true, { option: true }],

  // The steps the pages counted, in order; the server is never told.
  countedSteps: async ({}, use) => {
    await use([]);
  },

  blockedWrites: async ({}, use) => {
    await use([]);
  },

  page: async ({ page, baseURL, appLocale, appStorage, mockApi, configPatch, appCookie, countedSteps, blockedWrites }, use) => {
    const entries = { ...appStorage };
    if (appLocale) entries[LOCALE_KEY] = appLocale;
    // These tests are about the app; a new visitor without this cookie gets the landing page (landing.spec.js).
    if (appCookie) {
      await page.context().addCookies(["localhost", "127.0.0.1", "callforme.xyz"].map(domain => ({ name: "cfm_app", value: "1", domain, path: "/" })));
    }
    // Written once per tab, before the first page script; a reload keeps what the app itself stored since.
    await page.addInitScript(values => {
      if (sessionStorage.getItem("__e2e_seeded")) return;
      sessionStorage.setItem("__e2e_seeded", "1");
      for (const [key, value] of Object.entries(values)) localStorage.setItem(key, value);
    }, entries);

    await page.route("**/api/**", async route => {
      const request = route.request();
      if (new URL(request.url()).pathname === "/api/steps") {
        countedSteps.push(request.postDataJSON().step);
        await route.fulfill({ status: 204 });
        return;
      }
      if (request.method() !== "GET" && request.method() !== "HEAD") {
        blockedWrites.push(`${request.method()} ${new URL(request.url()).pathname}`);
        await route.fulfill({ status: 403, contentType: "application/json", body: "{}" });
        return;
      }
      await route.fallback();
    });

    if (mockApi) {
      await page.route("**/api/fx", route => route.fulfill({
        json: { base: "USD", rates: FX_RATES, asOf: "2026-01-01T00:00:00Z" }
      }));
      // The real config, with fixed prices and card payments off (an enabled card currency replaces its rate).
      const config = { ...(await testConfig(baseURL)), ...configPatch };
      await page.route("**/api/config", route => route.fulfill({ json: config }));
      // The sign-in window loads Google's, Facebook's and Telegram's scripts when it opens: not in a test.
      await page.route(/^https:\/\/(accounts\.google\.com|connect\.facebook\.net|telegram\.org)\//, route => route.abort());
      // No recorded sample call: the app shows its written sample (src/data/demoCall.js), the same on every server.
      await page.route(/\/api\/demo-call(\?|$)/, route => route.fulfill({ json: {} }));
      // The bonuses Account shows a guest, in money.
      await page.route("**/api/referral/terms", route => route.fulfill({ json: { referrerCredits: 2, inviteeCredits: 3 } }));
    }

    await use(page);
    expect(blockedWrites, "a guest test sent a write request to the server").toEqual([]);
  }
});

export { expect };

/**
 * Makes the page a signed-in account, by answering the server's reads from memory: nobody signs in, and no
 * account exists. `balance` is in credits; `freeCallSeconds` is the account's free first call still waiting (0: none).
 * Call before the page is opened.
 */
export async function asSignedIn(page, { balance = 0, freeCallSeconds = 0 } = {}) {
  const id = "00000000-0000-4000-8000-0000000000e2";
  const clientId = `user-${id.replaceAll("-", "")}`;
  // Every other read an account makes at start (payments, invites, devices) is not these tests' subject.
  await page.route("**/api/**", route => {
    const request = route.request();
    const path = new URL(request.url()).pathname;
    if (request.method() !== "GET" || ["/api/config", "/api/fx", "/api/demo-call", "/api/referral/terms"].includes(path)) {
      return route.fallback();
    }
    if (path === "/api/auth/me") {
      return route.fulfill({
        json: { authenticated: true, user: { id, username: "e2e", displayName: "E2E Tester" }, balanceClientId: clientId, freeCallSeconds }
      });
    }
    if (path.startsWith("/api/balance/")) return route.fulfill({ json: { clientId, balance, freeCallSeconds } });
    const lists = ["/api/calls", "/api/ton/deposits", "/api/account/oauth-apps"];
    return route.fulfill({ json: lists.includes(path) ? [] : {} });
  });
}

/** The visible one of the several "New call" buttons (sidebar on desktop, start card or round button on a phone). */
export function newCallButton(page, label = "New call") {
  return page.getByRole("button", { name: endsWith(label) }).filter({ visible: true }).first();
}

/** Button names start with the icon's ligature text ("call New call", "account_circle Account"). */
export function endsWith(label) {
  return new RegExp(`(^|\\s)${label.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}$`);
}

/** The open New call window. */
export function newCallDialog(page) {
  return page.locator("dialog[open]").filter({ has: page.locator(".new-call-form") });
}

export async function openHome(page, newCallLabel = "New call") {
  await page.goto("/");
  await expect(newCallButton(page, newCallLabel)).toBeEnabled();
}

export async function openNewCall(page, newCallLabel = "New call") {
  await openHome(page, newCallLabel);
  await newCallButton(page, newCallLabel).click();
  const dialog = newCallDialog(page);
  await expect(dialog).toBeVisible();
  return dialog;
}

/** Account: a tab of the bottom navigation on a phone, of the sidebar's navigation on desktop. */
export async function openAccount(page) {
  await openHome(page);
  await page.locator(".mobile-nav").getByRole("button", { name: endsWith("Account") }).click();
  await expect(page.locator(".acct")).toBeVisible();
}

/** Phone layout (the app switches at 780px). */
export function isPhone(page) {
  return page.viewportSize().width <= 780;
}

/** Opens the sample call: desktop shows it in the main column at once, a phone opens it from the call list. */
export async function openSampleCall(page) {
  await openHome(page);
  return showSampleCall(page);
}

/** The same, from wherever the app is, without loading the page again. */
export async function showSampleCall(page, title = "Sample call") {
  const header = page.locator(".call-header").filter({ visible: true });
  if (isPhone(page)) {
    await page.locator(".sidebar").getByText(title, { exact: true }).click();
  }
  await expect(header).toBeVisible();
  return header;
}

export function isMobileProject(testInfo) {
  return testInfo.project.name === "mobile";
}
