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
    postalAddress: "1 Test Road, Bengaluru 560001",
  },
  operator: {
    legalName: "Test Company (OPC) Private Limited",
    registeredOffice: "1 Test Road, Bengaluru 560001",
    companyNumber: "U00000KA2027OPC000000",
    customerCareEmail: "care@itsnearby.invalid",
    customerCarePhone: "+91 80 0000 0000",
  },
  grievancePeriods: { acknowledgeWithinHours: 24, resolveWithinDays: 7 },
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
    operationalStatus: "ACTIVE",
    lastUpdatedAt: "2026-12-10T08:00:00Z",
    ...overrides,
  };
}

// Its seconds look like a latitude, so every run proves the scanner tells them apart.
const daysAgo = (days) =>
  new Date(Date.now() - days * 86_400_000).toISOString().replace(/:[\d.]+Z$/, ":12.713Z");

/** ST-066: an offer card of API-21.1's preview and API-21.2's list. */
function offer(number, overrides = {}) {
  return {
    id: `0193b000-0000-7000-8000-0000000f${String(number).padStart(4, "0")}`,
    slug: `tap-${number}`,
    title: `Tap ${String(number).padStart(2, "0")}`,
    categoryId: plumbers.id,
    brand: "Jaquar",
    model: `J-${number}`,
    price: {
      type: "FIXED",
      amount: 100 * number,
      currency: "INR",
      confirmedAt: daysAgo(2),
      freshness: "FRESH",
    },
    stock: { status: "IN_STOCK", confirmedAt: daysAgo(2), freshness: "FRESH" },
    images: [],
    ...overrides,
  };
}

const MARKUP = "</script><script>window.hacked=1</script>";

/** The storefront's 22 offers: each freshness, a quote, and names that must break and be text. */
const storefrontOffers = [
  offer(1, {
    title: "Thermostaticshowermixervalveassembly",
    price: {
      type: "STARTING_AT",
      amount: 299,
      maxAmount: 999,
      unit: "squarefootinstalled",
      currency: "INR",
      confirmedAt: daysAgo(9),
      freshness: "AGING",
    },
    validUntil: "2027-03-31T18:29:59Z",
  }),
  offer(2, {
    price: { type: "FIXED", amount: 450, confirmedAt: "2026-09-01T08:00:00Z", freshness: "STALE" },
    stock: { status: "IN_STOCK", confirmedAt: "2026-09-01T08:00:00Z", freshness: "STALE" },
  }),
  offer(3, { price: { type: "QUOTE", currency: "INR", freshness: "STALE" }, stock: undefined }),
  // Markup and a right-to-left override in every text of the provider's: only ever text (S-10).
  offer(4, {
    title: `Bad title ${MARKUP}`,
    brand: `Bad brand ${MARKUP}`,
    model: `Bad model ${MARKUP}`,
    price: {
      type: "FIXED",
      amount: 5,
      unit: `Bad unit \u202e${MARKUP}`,
      currency: "INR",
      freshness: "STALE",
    },
  }),
  ...Array.from({ length: 18 }, (_, index) => offer(index + 5)),
];
const OFFERS_PAGE = 20;

/** Two offers of the service area, one with all that must never be sent, as an API bug would. */
const serviceAreaOffers = [
  offer(51, {
    title: "Leak repair",
    stock: { status: "IN_STOCK", quantity: 4321, confirmedAt: null, freshness: "FRESH" },
    addressText: "9th Block private",
    publicLocation: { lat: 12.9111, lon: 77.5999 },
    contacts: [{ kind: "PHONE", value: "+919812345678" }],
    sku: "SKU-PRIVATE-1",
    serviceDetails: { confirmedAt: daysAgo(9), freshness: "AGING" },
    descriptionKn: "ಸೋರಿಕೆ ಸರಿಪಡಿಸುತ್ತೇವೆ",
    batches: [
      {
        days: ["MON", "WED"],
        startTime: "18:00",
        endTime: "19:00",
        ageGroup: "ADULTS",
        level: "BEGINNER",
      },
    ],
  }),
  offer(52, { title: "Tap fitting", stock: undefined }),
];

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
      // A guest's answer says that there is a website, never which one (ST-121, DEC-107).
      hasWebsite: true,
      offersPreview: storefrontOffers.slice(0, 10),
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
      // Wrongly built on purpose, as an API bug would send it: a private point and address, a phone
      // and a website in a guest answer. The privacy scanner proves the pages drop them (LOC-05,
      // S-1, ST-121).
      hasWebsite: true,
      website: "https://ravi-plumbing.example.in/",
      publicLocation: { lat: 12.9111, lon: 77.5999, addressText: "9th Block private" },
      contacts: [{ kind: "PHONE", value: "+919812345678", isPrimary: true }],
      offersPreview: serviceAreaOffers,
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

/** ST-114: a kind of room for women, its rent for one person by the month. */
const room = (number, title, amount) =>
  offer(number, {
    title,
    categoryId: "pgs",
    brand: undefined,
    model: undefined,
    stock: undefined,
    price: { ...storefrontOffers[4].price, amount, unit: "month" },
    serviceDetails: { confirmedAt: daysAgo(1), freshness: "FRESH" },
    description: null,
    attributes: {
      stay_for: "WOMEN",
      stay_sharing: "DOUBLE",
      stay_food: true,
      stay_wifi: true,
      rental_min: 1,
      rental_min_period: "MONTH",
      rental_deposit: "One month's rent",
      rental_id_proof: true,
    },
    stay: { for: "WOMEN", included: ["FOOD", "WIFI"] },
    availability: { state: "NOT_CONFIRMED", confirmedAt: daysAgo(6) },
  });

/** ST-066: shops in each state of the offers' pages, in no list, search or sitemap. */
const shop = (number, name, overrides) => {
  const id = `0193b000-0000-7000-8000-0000000000e${number}`;
  const of = { id, slug: `shop-${number}`, name, businessName: name, locationType: "STOREFRONT" };
  return [id, branch({ ...of, directionsAvailable: true, offersPreview: [], ...overrides })];
};
const shops = new Map([
  shop(1, "Empty Shop"),
  shop(2, "Closed Shop", {
    operationalStatus: "PERMANENTLY_CLOSED",
    offersPreview: [offer(62, { stock: undefined })],
  }),
  shop(5, "Resting Shop", {
    operationalStatus: "TEMPORARILY_CLOSED",
    offersPreview: [offer(65, { categoryId: "unreadable" })],
  }),
  shop(6, "Left Shop", {
    managementStatus: "UNMANAGED",
    offersPreview: [offer(66, { stock: undefined, price: storefrontOffers[1].price })],
  }),
  // A shop that became a service area, its old address still in the answer (design §7).
  shop(4, "Moved Shop", {
    locationType: "SERVICE_AREA_ONLY",
    serviceArea: { summary: "Jayanagar", localityNames: ["Jayanagar"] },
    publicLocation: { lat: 12.9111, lon: 77.5999, addressText: "9th Block private" },
    offersPreview: [offer(61, { title: "Moved shop's tap", stock: undefined })],
  }),
  // ST-110: a rental, with a right-to-left override in its own texts.
  shop(7, "Koramangala Bikes", {
    offersPreview: [
      offer(67, {
        title: "Honda Activa 6G",
        categoryId: "rentals",
        brand: undefined,
        model: undefined,
        stock: undefined,
        price: { ...storefrontOffers[4].price, amount: 400, unit: "day" },
        serviceDetails: { confirmedAt: daysAgo(1), freshness: "FRESH" },
        description: null,
        attributes: {
          rental_min: 2,
          rental_min_period: "DAY",
          rental_deposit: `Refunded \u202e${MARKUP}`,
          rental_driving_licence: true,
          rental_bring: "Original licence, not a photo",
        },
        availability: { state: "NOT_CONFIRMED", confirmedAt: daysAgo(6) },
      }),
    ],
  }),
  // ST-114: a women-only PG. Wrongly built on purpose, as an API bug would send it: its address and
  // point are in the answer, and no page may show them (DEC-091 item 4, LOC-05).
  shop(8, "Lakshmi Ladies PG", {
    isStay: true,
    categories: [{ id: "pgs", name: "PG, hostels & co-living", nameKn: null }],
    locationType: "SERVICE_AREA_ONLY",
    directionsAvailable: false,
    serviceArea: { summary: "Koramangala", localityNames: ["Koramangala"] },
    publicLocation: { lat: 12.9111, lon: 77.5999, addressText: "9th Block private" },
    offersPreview: [room(68, "Double sharing room", 8500), room(69, "Single room", 14000)],
  }),
  shop(3, "Unmanaged Shop", { managementStatus: "UNMANAGED", offersPreview: undefined }),
]);
const UNREADABLE_SHOP = "0193b000-0000-7000-8000-0000000000e3";

function providerCard(found, distanceKm) {
  return {
    resultKind: "PROVIDER",
    group: "BUSINESS",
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
    operationalStatus: "ACTIVE",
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

/** ST-119 slice 6: a category of 60 shops, which the search answers 50 at a time. */
const electricians = { id: "0193b000-0000-7000-8000-00000000c002", slug: "electricians" };
const electricianShops = Array.from({ length: 60 }, (_, index) => ({
  ...providerCard(branches.get(storefrontId), 1 + index / 10),
  branchId: `0193b000-0000-7000-8000-${String(index + 1).padStart(12, "0")}`,
  name: `Electric Works ${index + 1}`,
  slug: `electric-works-${index + 1}`,
}));

function searchElectricians(url) {
  const start = Number(url.searchParams.get("cursor") ?? 0);
  const end = start + Number(url.searchParams.get("limit"));
  return {
    query: { interpretedLocation: null, didYouMean: null },
    location: { radiusKm: 50 },
    results: electricianShops.slice(start, end),
    nextCursor: end < electricianShops.length ? String(end) : null,
    notices: [],
  };
}

function search(url) {
  if (url.searchParams.get("categoryId") === electricians.id) return searchElectricians(url);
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
  "/v1/categories/by-slug/electricians": () => ({
    ...electricians,
    name: "Electricians",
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

/** ST-066 s2: API-21.3 for an offer above, its branch's summary with it; undefined for no other. */
function offerDetail(id) {
  const lists = [...branches.values(), ...shops.values()].map((of) => [
    of,
    of.id === storefrontId ? storefrontOffers : (of.offersPreview ?? []),
  ]);
  const [of, offers] = lists.find(([, listed]) => listed.some((item) => item.id === id)) ?? [];
  if (of === undefined) return undefined;
  return {
    description: `Fitted the same day.\nOne year's warranty. ${MARKUP}`,
    descriptionKn: null,
    attributes: { material: "BRASS", warranty: 12, note: MARKUP, unknownKey: "never shown" },
    batches: [],
    ...offers.find((item) => item.id === id),
    branch: {
      id: of.id,
      name: of.name,
      slug: of.slug,
      locationType: of.locationType,
      localityName: "Jayanagar",
      isVerifiedProvider: true,
    },
  };
}

/** API-60.2 for the offers' category: what gives their details labels and units. */
const attribute = (key, dataType, label, more = {}) => ({
  key,
  dataType,
  label,
  unit: null,
  isRequired: false,
  isIdentity: false,
  ...more,
});
const plumbersDetail = {
  id: plumbers.id,
  name: "Plumbers",
  kind: "MIXED",
  ancestors: [{ id: "home", name: "Home services" }],
  attributes: [
    attribute("material", "ENUM", "Material", {
      enumOptions: [{ value: "BRASS", label: "Brass" }],
    }),
    attribute("warranty", "UNIT_NUMBER", "Warranty", { unit: "months" }),
    attribute("note", "TEXT", "Note"),
  ],
  profile: {
    allowedPriceTypes: ["FIXED"],
    isStockTracked: true,
    areBatchesAllowed: true,
    isDirectoryOnly: false,
    isRestricted: false,
  },
};

const rentalsDetail = {
  ...plumbersDetail,
  id: "rentals",
  name: "Self-drive rentals",
  kind: "SERVICE",
  attributes: [
    attribute("rental_min_period", "ENUM", "Shortest rental, counted in", {
      enumOptions: [{ value: "DAY", label: "Days" }],
    }),
  ],
};

const pgsDetail = {
  ...rentalsDetail,
  id: "pgs",
  name: "PG, hostels & co-living",
  attributes: [
    attribute("rental_min_period", "ENUM", "Shortest stay, counted in", {
      enumOptions: [{ value: "MONTH", label: "Months" }],
    }),
    attribute("stay_food", "BOOLEAN", "Food"),
    attribute("stay_for", "ENUM", "Who can stay", {
      enumOptions: [{ value: "WOMEN", label: "Women" }],
    }),
  ],
};

/** S-12: an offer still answered though its business is hidden now, as the cache can hold one. */
const HIDDEN_SHOPS_OFFER = "0193b000-0000-7000-8000-0000000fbeef";
const HIDDEN_SHOP = "0193b000-0000-7000-8000-0000000000e9";

/** An offer the API fails to answer, for the page's error state. */
const UNREADABLE_OFFER = "0193b000-0000-7000-8000-0000000fdead";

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
  if (url.pathname === `/v1/categories/${plumbers.id}`) return [200, plumbersDetail];
  if (url.pathname === "/v1/categories/rentals") return [200, rentalsDetail];
  if (url.pathname === "/v1/categories/pgs") return [200, pgsDetail];
  const offerMatch = /^\/v1\/offers\/([^/]+)$/.exec(url.pathname);
  if (offerMatch) {
    if (offerMatch[1] === UNREADABLE_OFFER) return [503, { status: 503 }];
    if (offerMatch[1] === HIDDEN_SHOPS_OFFER) {
      const hidden = { ...offerDetail(storefrontOffers[4].id), id: HIDDEN_SHOPS_OFFER };
      const summary = { ...hidden.branch, id: HIDDEN_SHOP, name: "Hidden Shop", slug: "hidden" };
      return [200, { ...hidden, slug: "secret", title: "Secret thing", branch: summary }];
    }
    const found = offerDetail(offerMatch[1]);
    return found ? [200, found] : notFound();
  }
  const offersMatch = /^\/v1\/branches\/([^/]+)\/offers$/.exec(url.pathname);
  if (offersMatch) {
    const all = { [storefrontId]: storefrontOffers, [serviceAreaId]: serviceAreaOffers };
    if (offersMatch[1] === UNREADABLE_SHOP) return [503, { status: 503 }];
    const offers = shops.get(offersMatch[1])?.offersPreview ?? all[offersMatch[1]];
    if (offers === undefined) return notFound();
    const nextCursor = offers.length > OFFERS_PAGE ? "page-2" : null;
    return [200, { items: offers.slice(0, OFFERS_PAGE), nextCursor }];
  }
  const branchMatch = /^\/v1\/branches\/([^/]+)$/.exec(url.pathname);
  if (branchMatch) {
    const id = decodeURIComponent(branchMatch[1]);
    const found = branches.get(id) ?? shops.get(id);
    return found ? [200, found] : notFound();
  }
  return [503, { status: 503, code: "dependency_unavailable" }];
}

function notFound() {
  return [404, { status: 404, code: "not_found" }];
}

/** How often each path was asked for (ST-092): given back at /test/calls?path=… */
const calls = new Map();

/** Grafana as the web server sees it (ST-088): what it was sent, given back at /test/logs. */
const logs = [];

createServer((request, response) => {
  if (request.url === "/v1/logs") {
    let body = "";
    request.on("data", (part) => (body += part));
    request.on("end", () => {
      logs.push(body);
      response.end("{}");
    });
    return;
  }
  if (request.url === "/test/logs") {
    response.end(logs.join("\n"));
    return;
  }
  const url = new URL(request.url ?? "/", `http://127.0.0.1:${port}`);
  if (url.pathname === "/test/calls") {
    response.end(String(calls.get(url.searchParams.get("path")) ?? 0));
    return;
  }
  calls.set(url.pathname, (calls.get(url.pathname) ?? 0) + 1);
  const [status, body] = answerOf(url);
  response.writeHead(status, { "Content-Type": "application/json" });
  response.end(JSON.stringify(body));
}).listen(port, "127.0.0.1");
