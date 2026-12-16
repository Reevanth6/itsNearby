import { createServer } from "node:http";

// ST-080: GET /v1/legal/policies, the versions and the Grievance Officer the legal pages show.
const legalPolicies = {
  policies: [
    { type: "TERMS", version: "2026-12-01", effectiveDate: "2026-12-01" },
    { type: "PRIVACY", version: "2026-12-01", effectiveDate: "2026-12-01" },
  ],
  grievanceOfficer: {
    name: "Grievance Officer (to be named)",
    email: "grievance@itsnearby.invalid",
  },
};

// The API as the web server sees it in E2E runs (ST-042): the guest reads the profile, category
// and sitemap pages make on the server, answered from fixed fixtures. Any other path answers 503,
// so the pages that read nothing here keep their "couldn't load" states (BUG-017). The browser's
// own calls go to another origin and are scripted per test with page.route.
//
// Answers never change between runs: the web server's data cache keeps them up to 5 minutes and
// survives a restart in .next/cache.

const port = Number(process.env.STUB_API_PORT ?? 5999);

const storefrontId = "0193b000-0000-7000-8000-0000000000aa";
const serviceAreaId = "0193b000-0000-7000-8000-0000000000cc";
const pipeWorksId = "0193b000-0000-7000-8000-0000000000dd";

const plumbers = { id: "0193b000-0000-7000-8000-00000000c001", slug: "plumbers" };
const jayanagar = { id: "0193b000-0000-7000-8000-00000000a001", slug: "jayanagar" };

const everyDay = [1, 2, 3, 4, 5, 6, 7].map((dayOfWeek) => ({
  scheduleKind: "OPENING",
  dayOfWeek,
  opensAt: "09:00",
  closesAt: "18:00",
}));

function branch(overrides) {
  return {
    businessId: "0193b000-0000-7000-8000-0000000000bb",
    nameKn: null,
    businessNameKn: null,
    description: null,
    categories: [{ id: plumbers.id, name: "Plumbers", nameKn: "ಪ್ಲಂಬರ್‌ಗಳು" }],
    contacts: [],
    contactAccess: "SIGN_IN_REQUIRED",
    hours: { regular: everyDay, special: [], openNow: null, nextChange: null },
    isVerifiedProvider: true,
    managementStatus: "MANAGED",
    operationalStatus: "OPERATIONAL",
    lastUpdatedAt: "2026-12-10T08:00:00Z",
    ...overrides,
  };
}

const branches = new Map([
  [
    storefrontId,
    branch({
      id: storefrontId,
      slug: "sharma-hardware",
      name: "Sharma Hardware",
      nameKn: "ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್",
      businessName: "Sharma Hardware",
      description: "Pipes, taps and fittings.",
      locationType: "STOREFRONT",
      publicLocation: { lat: 12.9254, lon: 77.5936, addressText: "12, 4th Main, Jayanagar" },
      directionsAvailable: true,
    }),
  ],
  [
    serviceAreaId,
    branch({
      id: serviceAreaId,
      slug: "ravi-plumbing",
      name: "Ravi Plumbing",
      businessName: "Ravi Plumbing Services",
      locationType: "SERVICE_AREA_ONLY",
      serviceArea: {
        summary: "Jayanagar, JP Nagar, BTM Layout…",
        localityNames: ["Jayanagar", "JP Nagar", "BTM Layout", "Banashankari"],
        approxRadiusKm: 6,
      },
      directionsAvailable: false,
      // Wrongly built on purpose, as an API bug would send it: a private point and address and a
      // phone in a guest answer. The privacy scanner proves the pages drop them (LOC-05, S-1).
      publicLocation: { lat: 12.9111, lon: 77.5999, addressText: "9th Block private" },
      contacts: [{ kind: "PHONE", value: "+919812345678", isPrimary: true }],
    }),
  ],
  [
    pipeWorksId,
    branch({
      id: pipeWorksId,
      slug: "jayanagar-pipe-works",
      name: "Jayanagar Pipe Works",
      businessName: "Jayanagar Pipe Works",
      locationType: "STOREFRONT",
      publicLocation: { lat: 12.9301, lon: 77.5832, addressText: "7, 9th Block, Jayanagar" },
      directionsAvailable: true,
    }),
  ],
]);

function providerCard(found, distanceKm) {
  return {
    resultKind: "PROVIDER",
    source: "FIRST_PARTY",
    name: found.name,
    branchId: found.id,
    businessId: found.businessId,
    slug: found.slug,
    locationType: found.locationType,
    distanceKm,
    categories: [{ id: plumbers.id, name: "Plumbers" }],
    isVerifiedProvider: true,
    managementStatus: "MANAGED",
    contactAccess: "SIGN_IN_REQUIRED",
    operationalStatus: "OPERATIONAL",
  };
}

function plumberCards() {
  return [
    // A distance on a service area's card is wrong on purpose too: the page must not show it.
    providerCard(branches.get(serviceAreaId), 3.7),
    providerCard(branches.get(storefrontId), 1.2),
    providerCard(branches.get(pipeWorksId), 2.4),
  ];
}

function search(url) {
  const isPlumbers = url.searchParams.get("categoryId") === plumbers.id;
  return {
    query: { interpretedLocation: null, didYouMean: null },
    location: { radiusKm: Number(url.searchParams.get("radiusKm") ?? 5) },
    results: isPlumbers ? plumberCards() : [],
    nextCursor: null,
    notices: [],
  };
}

const bySlug = {
  "/v1/categories/by-slug/plumbers": (lang) => ({
    id: plumbers.id,
    slug: plumbers.slug,
    name: lang === "kn" ? "ಪ್ಲಂಬರ್‌ಗಳು" : "Plumbers",
    description: null,
    kind: "SERVICE",
    cluster: null,
    parentId: null,
    ancestors: [],
  }),
  "/v1/localities/by-slug/jayanagar": (lang) => ({
    id: jayanagar.id,
    slug: jayanagar.slug,
    name: lang === "kn" ? "ಜಯನಗರ" : "Jayanagar",
  }),
};

/** The answer for a path: [status, body]. */
function answerOf(url) {
  const lang = url.searchParams.get("lang");
  if (url.pathname === "/health") return [200, { status: "ok" }];
  if (url.pathname === "/v1/search") return [200, search(url)];
  if (url.pathname === "/v1/legal/policies") return [200, legalPolicies];
  if (url.pathname in bySlug) return [200, bySlug[url.pathname](lang)];
  if (/^\/v1\/(categories|localities)\/by-slug\//.test(url.pathname)) return notFound();
  if (url.pathname === "/v1/sitemap/category-localities") {
    const items = [
      { categorySlug: plumbers.slug, localitySlug: jayanagar.slug, firstPartyCount: 3 },
    ];
    return [200, { items, refreshedAt: "2026-12-14T00:00:00Z" }];
  }
  // DEC-043: one category's counted areas, named in the page language.
  if (url.pathname === `/v1/sitemap/category-localities/${plumbers.slug}`) {
    const localityName = lang === "kn" ? "ಜಯನಗರ" : "Jayanagar";
    const items = [{ localitySlug: jayanagar.slug, localityName, firstPartyCount: 3 }];
    return [200, { items, refreshedAt: "2026-12-14T00:00:00Z" }];
  }
  if (url.pathname.startsWith("/v1/sitemap/category-localities/")) return notFound();
  if (url.pathname === "/v1/sitemap/branches") {
    const items = [...branches.values()].map(({ id, slug, lastUpdatedAt }) => ({
      id,
      slug,
      lastUpdatedAt,
      isPermanentlyClosed: false,
    }));
    return [200, { items, nextCursor: null }];
  }
  const branchMatch = /^\/v1\/branches\/([^/]+)$/.exec(url.pathname);
  if (branchMatch) {
    const found = branches.get(decodeURIComponent(branchMatch[1]));
    return found ? [200, found] : notFound();
  }
  return [503, { status: 503, code: "dependency_unavailable" }];
}

function notFound() {
  return [404, { status: 404, code: "not_found" }];
}

createServer((request, response) => {
  const [status, body] = answerOf(new URL(request.url ?? "/", `http://127.0.0.1:${port}`));
  response.writeHead(status, { "Content-Type": "application/json" });
  response.end(JSON.stringify(body));
}).listen(port, "127.0.0.1");
