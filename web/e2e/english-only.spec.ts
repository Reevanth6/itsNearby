import { expect, test } from "@playwright/test";
import { isKannadaOffered } from "./languages";
import { ScriptedApi } from "./scripted-api";

// ST-096 (DEC-071): the site people get at launch is English only. Old and shared Kannada links
// open the same page in English, and nothing links, lists or offers a Kannada one.

test.skip(isKannadaOffered, "This build offers Kannada");

const profile = "/b/sharma-hardware-0193b000-0000-7000-8000-0000000000aa";

test("a Kannada browser gets English, with no language to switch to", async ({ browser }) => {
  const context = await browser.newContext({ locale: "kn-IN" });
  const page = await context.newPage();
  await new ScriptedApi().attach(page);
  await page.goto("/");

  await expect(page).toHaveURL(/\/en$/);
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
  await expect(page.getByRole("link", { name: "For businesses" })).toBeVisible();
  await expect(page.getByRole("link", { name: "ಕನ್ನಡ" })).toHaveCount(0);
  await context.close();
});

for (const path of ["", profile, "/c/plumbers/jayanagar", "/signin?returnTo=%2Fkn%2Fsearch"])
  test(`/kn${path} opens the same page in English`, async ({ page }) => {
    await new ScriptedApi().attach(page);
    const response = await page.goto(`/kn${path}`);

    expect(response?.status()).toBe(200);
    expect(new URL(page.url()).pathname + new URL(page.url()).search).toBe(`/en${path}`);
    await expect(page.locator("html")).toHaveAttribute("lang", "en");
    await expect(page.locator('link[rel="alternate"][hreflang="kn-IN"]')).toHaveCount(0);
  });

test("the sitemap lists no Kannada page", async ({ request }) => {
  const part = await (await request.get("/sitemaps/0.xml")).text();

  expect(part).toContain(`/en${profile}</loc>`);
  expect(part).not.toMatch(/\/kn[/<"]/);
});

test("the provider pages offer no other language", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto("/provider");

  await expect(page.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
  await expect(page.getByRole("button", { name: "ಕನ್ನಡ" })).toHaveCount(0);
});
