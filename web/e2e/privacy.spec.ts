import { expect, test, type APIRequestContext } from "@playwright/test";

// The privacy scanner over the public pages a guest gets (ST-042, LOC-05, ADR-12, security review
// S-1, UX-WEB-04): everything the server sends for the page, its HTML (markup, metadata, JSON-LD)
// and its RSC payload, holds no point, no private address and no phone. The web server reads the
// fixtures of stub-api.mjs, where the service-area plumber has localities only.

const serviceAreaProfile = "/b/ravi-plumbing-0193b000-0000-7000-8000-0000000000cc";
/** A category page lists the service-area plumber next to storefronts (cards carry no point). */
const scannedPages = [serviceAreaProfile, "/c/plumbers", "/c/plumbers/jayanagar"].flatMap(
  (path) => [`/en${path}`, `/kn${path}`],
);

const leaks: { what: string; pattern: RegExp }[] = [
  // Bengaluru's latitudes and longitudes with 3 or more decimals.
  { what: "a coordinate", pattern: /\b(1[23]|7[78])\.\d{3,}/ },
  { what: "a point's field", pattern: /"(lat|lon|latitude|longitude|geo|publicLocation)"/ },
  { what: "an address", pattern: /addressText|streetAddress|PostalAddress|4th Main|9th Block/ },
  { what: "a dialer link", pattern: /tel:/i },
  { what: "a phone number", pattern: /\+91|"telephone"|(?<![\d.])[6-9]\d{9}(?!\d)/ },
];

/** The page as the server sends it to a browser, and its RSC payload for a client navigation. */
async function served(request: APIRequestContext, path: string): Promise<string[]> {
  const html = await request.get(path);
  const payload = await request.get(path, { headers: { RSC: "1" } });
  expect(html.status(), path).toBe(200);
  expect(payload.status(), `${path} (RSC)`).toBe(200);
  return [await html.text(), await payload.text()];
}

for (const path of scannedPages) {
  test(`${path} sends no point, address or phone to a guest`, async ({ request }) => {
    for (const body of await served(request, path)) {
      const found = leaks
        .map(({ what, pattern }) => ({ what, match: pattern.exec(body)?.[0] }))
        .filter(({ match }) => match !== undefined);
      expect(found, path).toEqual([]);
    }
  });
}

test("the scanned pages show the plumber they are about", async ({ page }) => {
  await page.goto(`/en${serviceAreaProfile}`);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Ravi Plumbing");
  await expect(page.getByText("Jayanagar, JP Nagar, BTM Layout", { exact: false })).toBeVisible();

  await page.goto("/en/c/plumbers");
  await expect(page.getByRole("link", { name: "Ravi Plumbing", exact: true })).toBeVisible();
});
