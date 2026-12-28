import { STUB_API } from "./addresses";
import { expect, test, type APIResponse, type Page } from "./watched";

// ST-092 (DEC-094, design §4 and §6) on the built site: each page runs only the scripts that carry
// its response's nonce, no address is without a policy, and none is stored. That nothing is refused
// on any page that any test opens is `watched.ts`'s.

const SHOP = "/en/b/sharma-hardware-0193b000-0000-7000-8000-0000000000aa";
const ITEM = `${SHOP}/o/tap-5-0193b000-0000-7000-8000-0000000f0005`;
const PAGES = [
  "/en",
  "/en/search?q=fan",
  "/en/categories",
  "/en/c/plumbers",
  "/en/signin",
  "/en/grievance",
  "/en/legal/privacy",
  SHOP,
  ITEM,
  `${SHOP}/report`,
  "/provider",
  "/admin",
];
/** Addresses that no page has, where Next.js's own stored page or a blank one could come back. */
const UNKNOWN = [
  "/en/nothing-here",
  "/en/nothing/at/all",
  "/en/c/no-such-category",
  "/nothing",
  "/fr",
  "/fr/search",
  "/Provider",
  "/PROVIDER/claims/x",
  "/provider/typo",
  "/admin/typo",
  "/api/other",
  "/Robots.txt",
];
const FILES = [
  "/robots.txt",
  "/sitemap.xml",
  "/sitemaps/1.xml",
  "/icon.svg",
  "/apple-icon.png",
  "/brand/pin.svg",
  "/brand/share-card.png",
  "/api/revalidate",
];

const shortOf = (path: string) => path.replace(SHOP, "/en/b/…");

function policyOf(response: APIResponse): string {
  const policies = response
    .headersArray()
    .filter(({ name }) => name.toLowerCase() === "content-security-policy");
  expect(policies, response.url()).toHaveLength(1);
  return policies[0]!.value;
}
const nonceIn = (policy: string) => /script-src 'self' 'nonce-([^']+)' /.exec(policy)?.[1];

/** The page's scripts that a browser would run: the data for search engines is no script. */
function scriptsIn(html: string): string[] {
  return (html.match(/<script[^>]*>/g) ?? []).filter((tag) => !tag.includes("ld+json"));
}

for (const path of [...PAGES, ...UNKNOWN])
  test(`one policy, a nonce on every script, never stored: ${shortOf(path)}`, async ({
    request,
  }) => {
    const [first, second] = [await request.get(path), await request.get(path)];

    const nonce = nonceIn(policyOf(first));
    expect(nonce).toBeTruthy();
    expect(nonceIn(policyOf(second))).not.toBe(nonce);
    expect(first.headers()["cache-control"]).toContain("no-store");
    const scripts = scriptsIn(await first.text());
    expect(scripts.length).toBeGreaterThan(0);
    for (const script of scripts) expect(script).toContain(`nonce="${nonce}"`);
  });

for (const path of UNKNOWN)
  test(`an unknown address says so, and is a 404: ${path}`, async ({ page }) => {
    const response = await page.goto(path);

    expect(response?.status()).toBe(404);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("We can't find this page");
    await page.getByRole("link", { name: "Go to search" }).click();
    await expect(page).toHaveURL("/en/search");
  });

test("a bare address moves to its language, with a policy that allows nothing on the way", async ({
  request,
}) => {
  const moved = await request.get("/search?q=fan", { maxRedirects: 0 });
  expect([moved.status(), moved.headers().location]).toEqual([307, "/en/search?q=fan"]);
  expect(policyOf(moved)).toContain("default-src 'none'");
});

for (const path of FILES)
  test(`what isn't a page may do nothing: ${path}`, async ({ request }) => {
    const policy = policyOf(await request.get(path));
    expect(policy).toContain("default-src 'none'");
    expect(policy).not.toContain("script-src");
  });

test("a nonce that the visitor sends isn't used", async ({ request }) => {
  const chosen = { "Content-Security-Policy": "script-src 'nonce-chosen'" };
  for (const path of ["/en", "/en/nothing-here", "/provider"]) {
    const response = await request.get(path, { headers: chosen });
    expect(policyOf(response)).not.toContain("chosen");
    expect(await response.text()).not.toContain("chosen");
  }
});

test("a page asks the API once in five minutes, however often it is opened", async ({
  request,
}) => {
  const category = "/v1/categories/0193b000-0000-7000-8000-00000000c001";
  const calls = async () =>
    Number(await (await request.get(`${STUB_API}/test/calls?path=${category}`)).text());
  await request.get(ITEM);
  const before = await calls();
  for (let view = 0; view < 5; view++) expect((await request.get(ITEM)).status()).toBe(200);
  expect(await calls()).toBe(before);
});

test.describe("a script that someone got into a page", () => {
  test.use({ mayBeRefused: true });

  /** Opens `path` with a script and an `onerror` in its HTML, as an injection would write them. */
  async function openInjected(page: Page, path: string, isKeyKnown: boolean) {
    await page.route(
      (url) => url.pathname === path,
      async (route) => {
        const response = await route.fetch();
        const nonce = isKeyKnown ? ` nonce="${nonceIn(policyOf(response))}"` : "";
        const html = (await response.text()).replace(
          "<body>",
          `<body><script${nonce}>window.injected = true</script>` +
            `<img src="/no-such-image.png" alt="" onerror="window.injectedByImage = true">`,
        );
        expect(html).toContain("window.injected = true");
        await route.fulfill({ response, body: html });
      },
    );
    await page.goto(path, { waitUntil: "networkidle" });
    return page.evaluate(() => {
      const found = window as { injected?: boolean; injectedByImage?: boolean };
      return [found.injected ?? false, found.injectedByImage ?? false];
    });
  }

  for (const path of ["/en", SHOP, "/en/nothing-here"])
    test(`doesn't run: ${shortOf(path)}`, async ({ page }) => {
      expect(await openInjected(page, path, false)).toEqual([false, false]);
      // The page itself works all the same: only its own scripts, once they run, draw this link.
      await expect(page.getByRole("link", { name: "Sign in", exact: true })).toBeVisible();
    });

  test("would run with the response's nonce, so the test above can fail", async ({ page }) => {
    // No nonce can be put on an `onerror`, so that one is refused in any case.
    expect(await openInjected(page, "/en", true)).toEqual([true, false]);
  });
});

test("the logo leads home without waiting: its page was fetched ahead", async ({ page }) => {
  let asked = 0;
  page.on("request", (request) => {
    if (new URL(request.url()).pathname === "/en" && request.headers().rsc) asked += 1;
  });
  await page.goto(SHOP, { waitUntil: "networkidle" });
  expect(asked).toBe(1);

  await page.evaluate(() => Object.assign(window, { isSameLoad: true }));
  await page.locator("a.brand").click();

  await expect(page).toHaveURL("/en");
  await expect(page.locator("main.home")).toBeVisible();
  expect(await page.evaluate(() => "isSameLoad" in window)).toBe(true);
  expect(asked).toBe(1);
});
