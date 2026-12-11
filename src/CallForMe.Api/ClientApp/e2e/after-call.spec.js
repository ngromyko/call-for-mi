import { test, expect, asSignedIn, newCallButton, isPhone } from "./fixtures.js";

// A finished free call, as the server returns it.
const call = {
  id: "00000000-0000-4000-8000-00000000ca11",
  phoneNumber: "+48221234567",
  displayName: "Clinic on Main Street",
  prompt: "Book a visit for Friday",
  status: "Completed",
  language: "pl-PL",
  userLanguage: "en-US",
  createdAt: "2026-01-02T10:00:00Z",
  updatedAt: "2026-01-02T10:03:00Z",
  durationSeconds: 180,
  suggestions: [],
  transcript: [
    { id: "1", speaker: "Assistant", text: "Dzień dobry", translation: "Good morning", timestamp: "2026-01-02T10:00:05Z" },
    { id: "2", speaker: "Remote", text: "Słucham", translation: "Yes, hello", timestamp: "2026-01-02T10:00:09Z" }
  ],
  summary: { result: "achieved", outcome: "Booked for Friday at 15:00", keyPoint: "", nextStep: "" }
};

async function openFinishedCall(page, account) {
  await asSignedIn(page, account);
  await page.route(/\/api\/calls(\?|$)/, route => route.request().method() === "GET" ? route.fulfill({ json: [call] }) : route.fallback());
  await page.route(`**/api/calls/${call.id}`, route => route.request().method() === "GET" ? route.fulfill({ json: call }) : route.fallback());
  await page.goto("/");
  await expect(newCallButton(page)).toBeEnabled();
  await page.locator(isPhone(page) ? ".sidebar" : "body").getByText(call.displayName).filter({ visible: true }).first().click();
  const card = page.locator(".result-card").filter({ visible: true });
  await expect(card).toContainText("Booked for Friday");
  return card;
}

test.describe("the result of a finished call", () => {
  test("with nothing left on the balance, offers the top-up first and opens it", async ({ page }) => {
    const card = await openFinishedCall(page, { balance: 0 });
    const topUp = card.getByRole("button", { name: /Top up balance/ });
    await expect(topUp).toHaveClass(/primary/);
    await expect(card.getByRole("button")).toHaveCount(2);
    await topUp.click();
    await expect(page.locator(".ton-topup-panel").filter({ visible: true }).first()).toBeVisible();
  });

  test("with money for another call, only offers to call again", async ({ page }) => {
    const card = await openFinishedCall(page, { balance: 5 });
    await expect(card.getByRole("button")).toHaveCount(1);
    await expect(card.getByRole("button", { name: /Top up/ })).toHaveCount(0);
  });

  test("with the free call still waiting, does not ask for money", async ({ page }) => {
    const card = await openFinishedCall(page, { balance: 0, freeCallSeconds: 180 });
    await expect(card.getByRole("button", { name: /Top up/ })).toHaveCount(0);
  });
});

test.describe("top-up amounts", () => {
  test.use({ appStorage: { "cfm-currency": "PLN" } });

  test("stay inside their buttons when paying in coins", async ({ page }) => {
    await asSignedIn(page, { balance: 0 });
    await page.goto("/");
    await page.locator(".mobile-nav").getByRole("button", { name: /Wallet$/ }).click();
    const chips = page.locator(".pack-chip").filter({ visible: true });
    await expect(chips).toHaveCount(4);
    const spills = await chips.evaluateAll(list => list.filter(chip => chip.scrollWidth > chip.clientWidth + 1).length);
    expect(spills).toBe(0);
  });
});
