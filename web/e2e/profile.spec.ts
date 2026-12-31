import { isKannadaOffered, needsKannada } from "./languages";
import {
  enterCode,
  GOOD_CODE,
  requestCode,
  ScriptedApi,
  signedIn,
  untilCallCounted,
} from "./scripted-api";
import { expect, test, type Page } from "./watched";

// ST-042 profile and result-card journeys (SCR-WC-05, ADR-12, DEC-033, UX-WEB-01/02, LOC-05.1).
// The page's guest read comes from stub-api.mjs; the browser's signed-in reads and click events go
// to the scripted API.

const storefrontId = "0193b000-0000-7000-8000-0000000000aa";
const storefrontPath = `/en/b/sharma-hardware-${storefrontId}`;
const serviceAreaPath = "/en/b/ravi-plumbing-0193b000-0000-7000-8000-0000000000cc";
const PHONE = "+919900000001";

/** What the API answers a signed-in user: the guest answer with its contacts (API-21.1). */
const storefrontForUser = {
  id: storefrontId,
  slug: "sharma-hardware",
  name: "Sharma Hardware",
  locationType: "STOREFRONT",
  publicLocation: { lat: 12.9254, lon: 77.5936, addressText: "12, 4th Main, Jayanagar" },
  contacts: [{ kind: "PHONE", value: PHONE, isPrimary: true }],
  contactAccess: "AVAILABLE",
  directionsAvailable: true,
  hasWebsite: true,
  website: "https://sharma.example.in/shop",
};

/** The sign-in API, the contact read and the click events (204), as the browser calls them. */
function signedInApi(): ScriptedApi {
  return new ScriptedApi()
    .on(`GET /v1/branches/${storefrontId}`, () => ({ status: 200, body: storefrontForUser }))
    .on("POST /v1/events/contact-click", () => ({ status: 204 }));
}

/** A visitor who signed in before: the session comes back from the refresh cookie. */
async function returningUser(page: Page, api: ScriptedApi): Promise<void> {
  await page.context().addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  api.on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }));
  await api.attach(page);
}

test("a guest sees sign-in actions, the page's languages and no phone", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(storefrontPath);

  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Sharma Hardware");
  const bar = page.getByRole("group", { name: "Contact Sharma Hardware" });
  await expect(bar.getByRole("link", { name: "Sign in to call Sharma Hardware" })).toBeVisible();
  await expect(bar.getByRole("link", { name: "Directions Sharma Hardware" })).toBeVisible();
  await expect(page.locator('a[href^="tel:"]')).toHaveCount(0);
  if (isKannadaOffered)
    await expect(page.locator('link[rel="alternate"][hreflang="kn-IN"]')).toHaveAttribute(
      "href",
      new RegExp(`/kn/b/sharma-hardware-${storefrontId}$`),
    );
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute(
    "href",
    new RegExp(`${storefrontPath}$`),
  );
});

test("the Kannada profile is in Kannada", async ({ page }) => {
  needsKannada();
  await new ScriptedApi().attach(page);
  await page.goto(`/kn/b/sharma-hardware-${storefrontId}`);

  await expect(page.locator("html")).toHaveAttribute("lang", "kn");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್");
  await expect(page.getByRole("link", { name: /^ಕರೆ ಮಾಡಲು ಸೈನ್ ಇನ್ ಮಾಡಿ/ })).toBeVisible();
});

test("a service-area profile offers no Directions, even behind sign-in", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(serviceAreaPath);

  await expect(
    page.getByRole("link", { name: "Sign in to call Ravi Plumbing Services" }),
  ).toBeVisible();
  await expect(page.getByRole("link", { name: /directions/i })).toHaveCount(0);
});

test("the id alone redirects to the canonical path (UX-WEB-02)", async ({ page }) => {
  await page.goto(`/en/b/${storefrontId}`);

  await expect(page).toHaveURL(storefrontPath);
});

test("a branch that isn't public says so, with a 404", async ({ page }) => {
  const response = await page.goto("/en/b/gone-0193b000-0000-7000-8000-000000000999");

  expect(response?.status()).toBe(404);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText(
    "This listing is no longer available",
  );
});

test("a guest's Call signs in, comes back and calls once (ADR-12, ENG-04)", async ({ page }) => {
  const api = signedInApi();
  await api.attach(page);
  await page.goto(storefrontPath);

  await page.getByRole("link", { name: "Sign in to call Sharma Hardware" }).click();
  await requestCode(page, "9999900001");
  await untilCallCounted(page, () => enterCode(page, GOOD_CODE));

  await expect(page).toHaveURL(storefrontPath);
  await expect(page.getByRole("link", { name: "Call Sharma Hardware" })).toHaveAttribute(
    "href",
    `tel:${PHONE}`,
  );
  const read = api.callsTo("GET", `/v1/branches/${storefrontId}`);
  expect(read.at(-1)?.headers.authorization).toBe("Bearer access-1");
  await expect.poll(() => api.callsTo("POST", "/v1/events/contact-click").length).toBe(1);
  expect(api.callsTo("POST", "/v1/events/contact-click")[0].body).toMatchObject({
    branchId: storefrontId,
    kind: "CALL",
  });
});

test("a guest's Website signs in and opens it once, untold of us (ST-121)", async ({ page }) => {
  const api = signedInApi();
  await api.attach(page);
  const visits: (string | undefined)[] = [];
  await page.route("https://sharma.example.in/**", async (route) => {
    visits.push((await route.request().allHeaders()).referer);
    await route.fulfill({ contentType: "text/html", body: "<h1>The shop's own page</h1>" });
  });
  await page.goto(storefrontPath);
  await expect(page.getByText("sharma.example.in")).toHaveCount(0);

  await page.getByRole("link", { name: "Website Sharma Hardware, sign in first" }).click();
  await requestCode(page, "9999900001");
  await enterCode(page, GOOD_CODE);

  await expect(page.getByRole("heading", { name: "The shop's own page" })).toBeVisible();
  expect(visits).toEqual([undefined]);
  expect(api.callsTo("POST", "/v1/events/contact-click")).toEqual([]);

  // Back on the profile, the website isn't opened again.
  await page.goBack();
  await expect(page.getByRole("link", { name: "Website Sharma Hardware" })).toHaveAttribute(
    "href",
    "https://sharma.example.in/shop",
  );
  await expect(page).toHaveURL(storefrontPath);
  expect(visits).toHaveLength(1);
});

test("a signed-in card calls from the results with its rank (ENG-04)", async ({ page }) => {
  const card = {
    resultKind: "PROVIDER",
    group: "BUSINESS",
    source: "FIRST_PARTY",
    name: "Sharma Hardware",
    branchId: storefrontId,
    businessId: "0193b000-0000-7000-8000-0000000000bb",
    slug: "sharma-hardware",
    locationType: "STOREFRONT",
    distanceKm: 1.2,
    categories: [],
    isVerifiedProvider: true,
    managementStatus: "MANAGED",
    contactAccess: "AVAILABLE",
    primaryPhone: PHONE,
    directionsAvailable: true,
    operationalStatus: "ACTIVE",
  };
  const api = signedInApi().on("GET /v1/search", () => ({
    status: 200,
    body: {
      query: { interpretedLocation: null, didYouMean: null },
      location: { radiusKm: 5 },
      results: [card],
      nextCursor: null,
      notices: [],
    },
  }));
  await returningUser(page, api);
  await page.goto("/en/search?q=hardware&lat=12.935&lon=77.624");

  const call = page.getByRole("link", { name: "Call Sharma Hardware" });
  await expect(call).toHaveAttribute("href", `tel:${PHONE}`);
  await expect(page.getByRole("link", { name: "Directions Sharma Hardware" })).toHaveAttribute(
    "href",
    `${storefrontPath}?action=directions`,
  );
  await call.click();

  await expect.poll(() => api.callsTo("POST", "/v1/events/contact-click").length).toBe(1);
  expect(api.callsTo("POST", "/v1/events/contact-click")[0].body).toMatchObject({
    branchId: storefrontId,
    kind: "CALL",
    resultKind: "PROVIDER",
    rankPosition: 1,
  });
});
