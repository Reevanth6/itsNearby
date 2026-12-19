// PATCH /v1/provider/offers/{id} and POST /v1/provider/offers/{id}/confirm (API-50.5, API-50.6; ST-060 slice 2):
// 05 NFR-02.2's "offer update" in the load suite (design §17). Each write is one short transaction under the
// business, branch and offer locks, with the offer's histories and, as its offer is published, OfferingChanged.
// Other-API target: p95 ≤ 300 ms (NFR-02; perf/gate.json).
// One signed-in user per virtual user (lib/session.js), each the creator of a draft business with one branch and one
// offer of its own, so writes take turns only on their own branch's lock, as one provider's do. A draft's creator
// can't publish (security review S-2) and no owner can be made through the API, so the offers stay drafts and their
// writes send no OfferingChanged: the measure leaves out that one outbox row (perf/README.md, "Still to come").
// compose.perf.yml lifts the per-user write limit (03 §4.3, 120 a minute), which one virtual user passes in a
// second; the limiter still runs on every write, so its cost is measured (design B follow-up).
import http from "k6/http";
import { check } from "k6";
import { maxVusOf, optionsFor } from "./lib/profiles.js";
import { bearer, signInSetupTimeout, signInUsers } from "./lib/session.js";
import { summaryWriter, timedSetup } from "./lib/summary.js";
import { createdIdOf, firstItemIdOf, offerVersionOf } from "./lib/offer-answer.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));
const profile = __ENV.PERF_PROFILE || "smoke";
const writeKinds = ["patch", "confirm"];
const stockStatuses = ["IN_STOCK", "LOW_STOCK", "OUT_OF_STOCK"];

export const options = {
  ...optionsFor(profile, gate, "provider-offer-update", writeKinds),
  setupTimeout: signInSetupTimeout,
};

function json(token, extraHeaders = {}) {
  return { headers: { "Content-Type": "application/json", ...bearer(token), ...extraHeaders } };
}

function expectId(response, step) {
  const id = createdIdOf(response);
  if (id === null) throw new Error(`${step} answered ${response.status}: ${response.body}`);
  return id;
}

/** The first id a public list answers for a query (a category, a locality), or setup stops. */
function lookUp(path, step) {
  const id = firstItemIdOf(http.get(`${baseUrl}${path}`));
  if (id === null) throw new Error(`${step} found nothing at ${path}`);
  return id;
}

/** A draft business, its branch and one offer of a fan for one signed-in user (API-40.1, API-40.6, API-50.4). */
function offerOf(token, places) {
  const created = (path, body, step) =>
    expectId(
      http.post(
        `${baseUrl}${path}`,
        JSON.stringify(body),
        json(token, { "Idempotency-Key": crypto.randomUUID() }),
      ),
      step,
    );
  const businessId = created(
    "/v1/provider/businesses",
    {
      displayName: "Perf Fans and Lights",
      primaryCategoryId: places.plumbing,
      acknowledgeDuplicates: true,
    },
    "Business",
  );
  const branchId = created(
    "/v1/provider/branches",
    {
      businessId,
      name: "Perf Fans",
      locationType: "SERVICE_AREA_ONLY",
      localityId: places.locality,
      privateAddress: { line1: "Perf Lane", pincode: "560034", lat: 12.9352, lon: 77.6245 },
    },
    "Branch",
  );
  const offer = http.post(
    `${baseUrl}/v1/provider/offers`,
    JSON.stringify({
      branchId,
      newItem: {
        categoryId: places.fans,
        kind: "PRODUCT",
        name: "Ceiling fan",
        brand: "Perf",
        model: "Breeze",
      },
      priceType: "FIXED",
      priceAmount: 2499,
      stockStatus: "IN_STOCK",
    }),
    json(token, { "Idempotency-Key": crypto.randomUUID() }),
  );
  const version = offerVersionOf(offer);
  if (version === null) throw new Error(`Offer answered ${offer.status}: ${offer.body}`);
  return { token, offerId: expectId(offer, "Offer"), version };
}

export const setup = timedSetup(() => {
  const places = {
    plumbing: lookUp("/v1/categories?q=plumber", "Plumbing category"),
    fans: lookUp("/v1/categories?q=fans", "Fans category"),
    locality: lookUp("/v1/localities?q=Koramangala", "Koramangala"),
  };
  return { offers: signInUsers(baseUrl, maxVusOf(profile)).map((token) => offerOf(token, places)) };
});

// Each virtual user's own offer, and the version its next write names (If-Match). k6 gives every virtual user its own
// copy of this module.
let mine = null;

export default function (data) {
  mine ??= { ...data.offers[(__VU - 1) % data.offers.length] };
  const isPatch = __ITER % 2 === 0;
  const response = isPatch ? patch(mine) : confirm(mine);
  const version = offerVersionOf(response);
  check(response, {
    "status is 200": (result) => result.status === 200,
    "answer is an offer": () => version !== null,
  });
  if (version !== null) mine.version = version;
}

function patch(offer) {
  const body = JSON.stringify({ priceAmount: 2000 + Math.floor(Math.random() * 1000) });
  return http.patch(`${baseUrl}/v1/provider/offers/${offer.offerId}`, body, {
    ...json(offer.token, { "If-Match": `"${offer.version}"` }),
    tags: { kind: "patch", name: "PATCH /v1/provider/offers/{id}" },
  });
}

function confirm(offer) {
  const stockStatus = stockStatuses[Math.floor(Math.random() * stockStatuses.length)];
  return http.post(
    `${baseUrl}/v1/provider/offers/${offer.offerId}/confirm`,
    JSON.stringify({ fields: ["PRICE", "STOCK"], stockStatus }),
    {
      ...json(offer.token, { "Idempotency-Key": crypto.randomUUID() }),
      tags: { kind: "confirm", name: "POST /v1/provider/offers/{id}/confirm" },
    },
  );
}

export const handleSummary = summaryWriter("provider-offer-update");
