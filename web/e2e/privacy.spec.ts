import { LOCALES } from "./languages";
import { expect, test, type APIRequestContext } from "./watched";

// The privacy scanner over the public pages a guest gets (ST-042, LOC-05, ADR-12, security review
// S-1, UX-WEB-04): everything the server sends for the page, its HTML (markup, metadata, JSON-LD)
// and its RSC payload, holds no point, no private address, no phone and no website. The web server
// reads the fixtures of stub-api.mjs, where the service-area plumber has localities only.

const serviceAreaProfile = "/b/ravi-plumbing-0193b000-0000-7000-8000-0000000000cc";
/** ST-066 s2: the plumber's own offer, whose answer wrongly holds all that must never be sent. */
const leakRepair = `${serviceAreaProfile}/o/tap-51-0193b000-0000-7000-8000-0000000f0051`;
/** A shop that became a service area; the API still sends its old address (ST-066 design §7). */
const movedShop = "/b/shop-4-0193b000-0000-7000-8000-0000000000e4";
/** A category page lists the service-area plumber next to storefronts (cards carry no point). */
const scannedPages = [
  serviceAreaProfile,
  `${serviceAreaProfile}/offers`,
  movedShop,
  `${movedShop}/offers`,
  leakRepair,
  `${movedShop}/o/tap-61-0193b000-0000-7000-8000-0000000f0061`,
  "/c/plumbers",
  "/c/plumbers/jayanagar",
].flatMap((path) => LOCALES.map((locale) => `/${locale}${path}`));

const leaks: { what: string; pattern: RegExp }[] = [
  // Bengaluru's latitudes and longitudes with 3 or more decimals, not a moment's seconds
  // ("T09:41:12.713Z").
  { what: "a coordinate", pattern: /(?<!:\d\d:)\b(1[23]|7[78])\.\d{3,}/ },
  { what: "a point's field", pattern: /"(lat|lon|latitude|longitude|geo|publicLocation)"/ },
  { what: "an address", pattern: /addressText|streetAddress|PostalAddress|4th Main|9th Block/ },
  // The fixture's quantity as a number of its own: a list also holds the time in milliseconds.
  {
    what: "the provider's own stock facts",
    pattern: /SKU-PRIVATE|"sku"|"quantity"|(?<!\d)4321(?!\d)/,
  },
  { what: "a dialer link", pattern: /tel:/i },
  // A guest is told that there is a website, never which (ST-121, DEC-107).
  { what: "a website", pattern: /ravi-plumbing\.example|"website":/ },
  { what: "a phone number", pattern: /\+91|"telephone"|(?<![\d.])[6-9]\d{9}(?!\d)/ },
];

/** The page as the server sends it to a browser, and its RSC payload for a client navigation. */
async function served(request: APIRequestContext, path: string, status = 200): Promise<string[]> {
  const html = await request.get(path);
  const payload = await request.get(path, { headers: { RSC: "1" } });
  expect(html.status(), path).toBe(status);
  // Next answers a payload 200 whatever its page is.
  expect(payload.status(), `${path} (RSC)`).toBe(200);
  return [await html.text(), await payload.text()];
}

/**
 * A script's or style's name ends in its content's hash, 16 characters that can hold ten digits in a
 * row (`layout-2001f9663653791a.js`). Only that hash is left out, never the rest of a name.
 */
const withoutFileHashes = (body: string) =>
  body.replace(/(?<=[-./])[0-9a-f]{16}(?=\.(?:js|css)\b)/g, "");

/**
 * Next.js sends a page's data in pieces, a script each, and cuts it anywhere: in the middle of a
 * file's name, and as well of a phone number. Read as one text, as the browser does.
 */
const inOnePiece = (page: string) =>
  page.replace(/"\]\)<\/script><script[^>]*>self\.__next_f\.push\(\[1,"/g, "");

const leaksIn = (page: string) => {
  const body = withoutFileHashes(inOnePiece(page));
  return leaks
    .map(({ what, pattern }) => ({ what, match: pattern.exec(body)?.[0] }))
    .filter(({ match }) => match !== undefined);
};

test("the scanner reads past a script's hash, and nothing else", () => {
  const phone = { what: "a phone number", match: "9663653791" };
  expect(leaksIn('"static/chunks/app/layout-2001f9663653791a.js"')).toEqual([]);
  for (const text of ["call 9663653791", "f9663653791a", "2001f9663653791a", "/9663653791.js"])
    expect(leaksIn(text), text).toEqual([phone]);
});

test("the scanner reads across the pieces a page's data is sent in", () => {
  const seam = '"])</script><script nonce="YjM4">self.__next_f.push([1,"';
  expect(leaksIn(`"static/chunks/5950-877${seam}f6556925994d1.js"`)).toEqual([]);
  expect(leaksIn(`call 98450${seam}12345`)).toEqual([
    { what: "a phone number", match: "9845012345" },
  ]);
});

test("the scanner tells a quantity from a moment that holds its digits", () => {
  const quantity = { what: "the provider's own stock facts", match: "4321" };
  expect(leaksIn('"now":1798143210424')).toEqual([]);
  for (const text of ['"left":4321}', "4321 left", ">4321<"])
    expect(leaksIn(text), text).toEqual([quantity]);
});

for (const path of scannedPages) {
  test(`${path} sends no point, address, phone or website to a guest`, async ({ request }) => {
    for (const body of await served(request, path)) expect(leaksIn(body), path).toEqual([]);
  });
}

test("S-12: a hidden business's offer is a 404 that names neither", async ({ request }) => {
  const path =
    "/en/b/hidden-0193b000-0000-7000-8000-0000000000e9/o/secret-0193b000-0000-7000-8000-0000000fbeef";
  for (const body of await served(request, path, 404))
    expect(body).not.toMatch(/Secret thing|Hidden Shop/);
  // Nor by a redirect from another business's path, whose address would hold both names.
  const elsewhere = `/en${serviceAreaProfile}/o/0193b000-0000-7000-8000-0000000fbeef`;
  const answer = await request.get(elsewhere, { maxRedirects: 0 });
  expect(answer.status()).toBe(404);
  expect(JSON.stringify(answer.headers()) + (await answer.text())).not.toMatch(
    /secret|hidden-0193/i,
  );
});

test("a list or an offer that isn't public is a 404 that says nothing of it", async ({
  request,
}) => {
  const unknown = "0193b000-0000-7000-8000-00000000dead";
  for (const path of [`/en/b/any-${unknown}/offers`, `/en${serviceAreaProfile}/o/any-${unknown}`])
    for (const body of await served(request, path, 404)) expect(leaksIn(body), path).toEqual([]);
});

test("the scanned pages show the plumber they are about", async ({ page }) => {
  await page.goto(`/en${serviceAreaProfile}`);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Ravi Plumbing Services");
  await expect(page.getByText("Jayanagar, JP Nagar, BTM Layout", { exact: false })).toBeVisible();

  await page.goto(`/en${serviceAreaProfile}/offers`);
  await expect(page.getByRole("heading", { level: 2, name: "Leak repair" })).toBeVisible();

  await page.goto(`/en${leakRepair}`);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Leak repair");

  await page.goto("/en/c/plumbers");
  await expect(page.getByRole("link", { name: "Ravi Plumbing", exact: true })).toBeVisible();
});
