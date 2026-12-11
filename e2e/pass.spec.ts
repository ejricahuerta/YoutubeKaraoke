/**
 * Day passes (ADR 0030). The database is unreachable in these tests, so anything that would
 * call it fails at once: that shows what a person sees when it is down, and that the pages
 * themselves never need it until someone acts.
 */
import { expect, test } from "@playwright/test";
import { PHONE } from "./session";

test("the start page offers a day pass by email, and says what happened to a request", async ({ page }) => {
  await page.goto("/");
  const card = page.locator("#day-pass");
  await expect(card.getByRole("heading", { name: "Party going longer?" })).toBeVisible();
  await expect(card.getByText("Get a day pass: no time limit for 24 hours.")).toBeVisible();
  await expect(card.getByRole("link", { name: "Have a code?" })).toHaveAttribute("href", "/pass");

  const posted = page.waitForRequest((r) => r.url().endsWith("/api/passes") && r.method() === "POST");
  await card.getByLabel("Email address").fill("ana@example.com");
  await card.getByRole("button", { name: "Get pass" }).click();
  expect((await posted).postData()).toBe("email=ana%40example.com");
  // The database is down here, so the request is not taken, and the page says so.
  await expect(page).toHaveURL("/?pass=unavailable#day-pass");
  await expect(card.getByRole("status")).toHaveText("Something went wrong. Try again.");

  await page.goto("/?pass=requested");
  await expect(card.getByRole("status")).toHaveText("Thanks! Check your email soon.");
});

test("phones are not offered a day pass: they never start sessions", async ({ browser }) => {
  const context = await browser.newContext({ ...PHONE });
  const page = await context.newPage();
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Party going longer?" })).toHaveCount(0);
  await context.close();
});

test("the emailed link fills in the code, and starts nothing until the button is pressed", async ({ page }) => {
  const posts: string[] = [];
  page.on("request", (r) => void (r.method() === "POST" && posts.push(r.url())));
  await page.goto("/pass/abcdefgh");
  await expect(page.getByRole("heading", { name: "Use your day pass" })).toBeVisible();
  await expect(page.getByLabel("Pass code")).toHaveValue("ABCD-EFGH");
  expect(posts).toEqual([]);

  await page.getByRole("button", { name: "Start my day pass" }).click();
  await expect(page).toHaveURL("/pass?error=unavailable");
  await expect(page.getByRole("alert").filter({ hasText: /\S/ })).toHaveText("Something went wrong. Try again.");
});

test("a code can be typed in, and a bad one is explained", async ({ page }) => {
  await page.goto("/pass?error=expired");
  await expect(page.getByLabel("Pass code")).toHaveValue("");
  await expect(page.getByRole("alert").filter({ hasText: /\S/ })).toHaveText("That pass has ended.");
});

test("a phone opening the link is told to use the code on the big screen", async ({ browser }) => {
  const context = await browser.newContext({ ...PHONE });
  const page = await context.newPage();
  await page.goto("/pass/ABCDEFGH");
  await expect(page.getByRole("heading", { name: "Use it on the big screen" })).toBeVisible();
  await expect(page.getByText("ABCD-EFGH")).toBeVisible();
  await expect(page.getByRole("button", { name: "Start my day pass" })).toHaveCount(0);
  await context.close();
});

test("the admin page takes only the right password", async ({ page }, testInfo) => {
  // Sign-ins are limited per address; its own address keeps repeated runs under the limit.
  await page.setExtraHTTPHeaders({ "x-forwarded-for": `198.51.100.${testInfo.repeatEachIndex + testInfo.retry * 10 + 1}` });
  await page.goto("/admin");
  await page.getByLabel("Admin password").fill("not-the-password");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("alert").filter({ hasText: /\S/ })).toHaveText("That's not the password.");

  await page.getByLabel("Admin password").fill("e2e-only-admin-password");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { name: "Day passes" })).toBeVisible();
  await expect(page.getByText(/Email is not set up/)).toBeVisible();
  await expect(page.getByText(/The database didn't answer/)).toBeVisible();

  await page.getByRole("button", { name: "Sign out" }).click();
  await expect(page.getByLabel("Admin password")).toBeVisible();
});
