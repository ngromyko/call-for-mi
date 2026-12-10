import { defineConfig, devices } from "@playwright/test";

// UI tests against a running server that serves the built client (dotnet run, then npm run build).
// They act as a guest only: no sign-in, no calls, no payments. See e2e/fixtures.js.
const baseURL = process.env.E2E_BASE_URL || "http://localhost:5226";

// The cookie notice shows only under the live host name. Against a local server the test browser is told that
// this name is the local server, so the notice can be tested without a single request reaching the live site.
const local = new URL(baseURL);
const isLocal = ["localhost", "127.0.0.1"].includes(local.hostname);
const launchOptions = isLocal
  ? { args: [`--host-resolver-rules=MAP callforme.xyz 127.0.0.1:${local.port || 80}`] }
  : {};

export default defineConfig({
  testDir: "./e2e",
  // Kept inside ClientApp, away from ../wwwroot (the build output), and ignored by git.
  outputDir: "./test-results",
  reporter: [["list"], ["html", { outputFolder: "./playwright-report", open: "never" }]],
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  timeout: 30_000,
  expect: { timeout: 7_000 },
  use: {
    baseURL,
    // The installed Chrome: no browser download needed.
    channel: "chrome",
    launchOptions,
    // The app's service worker would cache responses and bypass page.route mocks.
    serviceWorkers: "block",
    // Fixed so automatic choices (currency from the time zone, language from the browser) are the same everywhere.
    locale: "en-US",
    timezoneId: "UTC",
    trace: "retain-on-failure",
    screenshot: "only-on-failure"
  },
  projects: [
    {
      name: "desktop",
      use: { ...devices["Desktop Chrome"], channel: "chrome", viewport: { width: 1280, height: 800 } }
    },
    {
      name: "mobile",
      use: {
        ...devices["Desktop Chrome"],
        channel: "chrome",
        viewport: { width: 390, height: 844 },
        deviceScaleFactor: 3,
        isMobile: true,
        hasTouch: true
      }
    }
  ]
});
