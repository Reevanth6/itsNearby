// PATCH /v1/provider/offers/{id} and POST /v1/provider/offers/{id}/confirm (API-50.5, API-50.6; ST-060 slice 2):
// 05 NFR-02.2's "offer update" in the load suite (design §17). Each write is one short transaction under the
// business, branch and offer locks, with the offer's histories and, as its offer is published, OfferingChanged, which
// the worker indexes meanwhile, as in production.
// Other-API target: p95 ≤ 300 ms (NFR-02; perf/gate.json).
// One signed-in shop owner per virtual user, each with one published offer of their own, so writes take turns only on
// their own branch's lock, as one provider's do. perf/data/provider-owners.sql writes the shops (design §23.16 item 5):
// no API makes an owner without a claim that staff approve. Over the stocked shops only (PERF_STOCKED_SHOPS=1).
// compose.perf.yml lifts the per-user write limit (03 §4.3, 120 a minute), which one virtual user passes in a
// second; the limiter still runs on every write, so its cost is measured (design B follow-up).
import http from "k6/http";
import { check } from "k6";
import { maxVusOf, optionsFor } from "./lib/profiles.js";
import { bearer, signInSetupTimeout, signInUsers } from "./lib/session.js";
import { summaryWriter, timedSetup } from "./lib/summary.js";
import { offerVersionOf } from "./lib/offer-answer.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));
const profile = __ENV.PERF_PROFILE || "smoke";
const writeKinds = ["patch", "confirm"];
const stockStatuses = ["IN_STOCK", "LOW_STOCK", "OUT_OF_STOCK"];
// Owner n of provider-owners.sql has the nth phone of the test range from this one, and the offer with n in its id.
const firstOwnerPhone = 0;

export const options = {
  ...optionsFor(profile, gate, "provider-offer-update", writeKinds),
  setupTimeout: signInSetupTimeout,
};

function json(token, extraHeaders = {}) {
  return { headers: { "Content-Type": "application/json", ...bearer(token), ...extraHeaders } };
}

/** An owner's own offer, with the version an earlier run's writes left it at. */
function offerOf(token, ownerNumber) {
  const offerId = `00000000-0000-7000-9002-${ownerNumber.toString(16).padStart(12, "0")}`;
  const response = http.get(`${baseUrl}/v1/provider/offers/${offerId}`, json(token));
  const version = offerVersionOf(response);
  if (version === null)
    throw new Error(`Owner ${ownerNumber}'s offer answered ${response.status}: ${response.body}`);
  return { token, offerId, version };
}

export const setup = timedSetup(() => ({
  offers: signInUsers(baseUrl, maxVusOf(profile), firstOwnerPhone).map(offerOf),
}));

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
