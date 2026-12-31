// GET /v1/branches/{id}/offers, the first page (API-21.2), and GET /v1/offers/{id} (API-21.3), ST-060: what a customer
// opens after a search. Over the stocked shops only (perf/data/stocked-shops.sql, PERF_STOCKED_SHOPS=1; design §23.16
// item 6), whose catalog is full: a shop with 999 offers, one with 5, and one offer. Each kind is held to the target
// by itself, as a slow list of a large shop would hide among the quick ones.
// Other-API target: p95 ≤ 300 ms (NFR-02; perf/gate.json).
import http from "k6/http";
import { check } from "k6";
import { offerIdOf, offerPageOf } from "./lib/offer-answer.js";
import { optionsFor } from "./lib/profiles.js";
import { documentIdOf, shopCountOf, shopDocumentNumberOf } from "./lib/stocked-shops.js";
import { summaryWriter, timedSetup } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const documentCount = Number(__ENV.PERF_SEARCH_DOCUMENTS);
const gate = JSON.parse(open("../gate.json"));

const fullOfferCount = 999;
const smallOfferCount = 5;
const pageSize = 20; // PublicOfferEndpoints.DefaultPageSize

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "offer-pages", [
  "full_list",
  "small_list",
  "detail",
]);

/** The document number of any shop that lists `offerCount`. */
function anyShop(offerCount) {
  const shopIndex = Math.floor(Math.random() * shopCountOf(offerCount, documentCount));
  return shopDocumentNumberOf(offerCount, shopIndex);
}

function openList(shopDocumentNumber, tags) {
  return http.get(`${baseUrl}/v1/branches/${documentIdOf(shopDocumentNumber)}/offers`, { tags });
}

function openOffer(offerId, tags) {
  return http.get(`${baseUrl}/v1/offers/${offerId}`, { tags });
}

function isFullPage(response) {
  const page = offerPageOf(response);
  return page !== null && page.offerCount === pageSize && page.hasMore;
}

function isSmallPage(response) {
  const page = offerPageOf(response);
  return page !== null && page.offerCount === smallOfferCount && !page.hasMore;
}

// Each kind opens another shop or offer every time, and says what its answer must be: a list that came back empty is
// quick, and the gate judges only time and errors.
const pages = {
  full_list: (tags) => ({
    response: openList(anyShop(fullOfferCount), { ...tags, name: "GET /v1/branches/{id}/offers" }),
    isExpected: isFullPage,
  }),
  small_list: (tags) => ({
    response: openList(anyShop(smallOfferCount), { ...tags, name: "GET /v1/branches/{id}/offers" }),
    isExpected: isSmallPage,
  }),
  detail: (tags) => {
    const offerNumber = 1 + Math.floor(Math.random() * fullOfferCount);
    const offerId = documentIdOf(anyShop(fullOfferCount) + offerNumber);
    return {
      response: openOffer(offerId, { ...tags, name: "GET /v1/offers/{id}" }),
      isExpected: (response) => offerIdOf(response) === offerId,
    };
  },
};
const pageKinds = Object.keys(pages);

/** Stops the run when a page isn't what the stocked shops give, as over the other shape. Its requests carry no kind. */
export const setup = timedSetup(() => {
  for (const kind of pageKinds) {
    const { response, isExpected } = pages[kind]({});
    if (!isExpected(response))
      throw new Error(
        `The ${kind} page isn't the stocked shops': ${response.status} ${response.body}`,
      );
  }
  return {};
});

export default function () {
  const kind = pageKinds[__ITER % pageKinds.length];
  const { response, isExpected } = pages[kind]({ kind });
  check(response, {
    "status is 200": (result) => result.status === 200,
    "answer is the page": isExpected,
  });
}

export const handleSummary = summaryWriter("offer-pages");
