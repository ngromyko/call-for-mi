import { test, expect, openHome } from "./fixtures.js";

// Visitors from ads open the site inside Instagram's or Facebook's own browser. Sign-in there has to leave for the
// phone's browser; when the app blocks that, the person must see what to do instead of a button that does nothing.
// Only the first step is watched: providers' pages are never loaded.

const IPHONE = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/22G86";
const INSTAGRAM = `${IPHONE} Instagram 421.1.6.39.52 (iPhone14,4; iOS 18_6; en_US; en; scale=3.00; 1125x2436; 1)`;
const FACEBOOK = `${IPHONE} [FBAN/FBIOS;FBAV/530.0.0.40.70;FBDV/iPhone14,4;FBSN/iOS;FBSV/18.6]`;

async function tapAndWatch(page, button) {
  const session = await page.context().newCDPSession(page);
  await session.send("Page.enable");
  const asked = [];
  session.on("Page.frameRequestedNavigation", event => asked.push(event.url));
  await page.route(/^https:\/\/([a-z]+\.)*(facebook|google)\.com\//, route => route.abort());
  await openHome(page);
  await page.locator("[data-try-free]").filter({ visible: true }).click();
  await page.locator(button).click();
  await expect.poll(() => asked.length).toBeGreaterThan(0);
  return asked[0];
}

test.describe("Instagram on an iPhone", () => {
  test.use({ userAgent: INSTAGRAM });

  for (const provider of ["google", "facebook"]) {
    test(`${provider} leaves through Instagram's own link, and a blocked way out is explained`, async ({ page }) => {
      const target = await tapAndWatch(page, `.${provider}-login`);
      expect(target).toMatch(/^instagram:\/\/extbrowser\/\?url=https?%3A%2F%2F/);
      expect(decodeURIComponent(target)).toContain(`signin=${provider}`);

      const note = page.locator(".in-app-note");
      await expect(note).toBeInViewport();
      await expect(note).toContainText("Open in browser");
      await expect(note.getByRole("button", { name: "Copy link" })).toBeVisible();
      // The app's own "Open in browser" takes the page's address: it continues the same sign-in.
      expect(page.url()).toContain(`signin=${provider}`);
      // Reloaded in here, the same address opens the sign-in window instead of a bare page.
      await page.reload();
      await expect(page.locator("dialog[open] .google-login")).toBeVisible();
    });
  }
});

test.describe("Facebook on an iPhone", () => {
  test.use({ userAgent: FACEBOOK });

  test("google goes to Safari, facebook stays in place", async ({ page }) => {
    expect(await tapAndWatch(page, ".google-login")).toMatch(/^x-safari-https?:\/\//);
  });
  test("facebook opens Facebook's own page", async ({ page }) => {
    expect(await tapAndWatch(page, ".facebook-login")).toContain("facebook.com/v21.0/dialog/oauth");
  });
});

test.describe("arriving in the phone's browser", () => {
  test("?signin=facebook goes straight on to Facebook", async ({ page }) => {
    const asked = page.waitForRequest(/facebook\.com\/v21\.0\/dialog\/oauth/);
    await page.route(/^https:\/\/www\.facebook\.com\//, route => route.abort());
    await page.goto("/?signin=facebook").catch(() => {});
    await asked;
  });
});
