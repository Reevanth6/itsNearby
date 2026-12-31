// What GET /v1/search is asked in the perf mixes (API-20.1, ST-032), over the synthetic documents
// perf/data/search-documents.sql loads across Bengaluru (40 000 for smoke, 5 lakh for baseline): the
// queries, where the searcher stands, and the URL. Shared by search-mix.js (search, search-signed-in)
// and search-filters.js; discovery-home.js takes its origins from here. Imports nothing of k6's, so Node can
// test it (perf/test/search-queries.test.mjs).
// Keep it stable: the gate compares runs of one scenario, so a changed mix needs new scenario names or
// a new dataset version (the shape-version line of that SQL), as the zero kind (ST-034, version 2) and
// the place queries with filters below had (version 3).

// Where the searcher stands: the synthetic documents cover the core city, so the edge origin has
// to expand the radius.
export const cityOrigins = [
  { lat: 12.9352, lon: 77.6245 }, // Koramangala
  { lat: 12.925, lon: 77.5938 }, // Jayanagar
  { lat: 13.0031, lon: 77.5643 }, // Malleshwaram
  { lat: 12.9698, lon: 77.75 }, // Whitefield
];
export const edgeOrigin = { lat: 13.22, lon: 77.7 }; // near the airport, outside the synthetic area

export const queries = [
  { kind: "en", q: "plumber" },
  { kind: "en", q: "ceiling fan" },
  { kind: "en", q: "electrician near me" },
  { kind: "en", q: "sarees" },
  { kind: "kn", q: "ಕೊಳಾಯಿ" },
  { kind: "kn", q: "ಸೀರೆ ಅಂಗಡಿ" },
  { kind: "kn", q: "ಎಸಿ ರಿಪೇರಿ" },
  { kind: "transliterated", q: "nalli repair" },
  { kind: "transliterated", q: "seere" },
  { kind: "typo", q: "plumbr" },
  { kind: "typo", q: "electricain" },
  { kind: "location", q: "plumber in whitefield" },
  { kind: "location", q: "sarees near koramangala" },
  { kind: "sparse", q: "ac repair", origin: edgeOrigin },
  { kind: "sparse", q: "electrician", origin: edgeOrigin },
  // A query of only a place matches everything in reach, so it takes the other probe, nearest first
  // (PlaceSearchSql.PlaceProbeSql, DEC-024); a category browse matches through the category index.
  { kind: "place", q: "whitefield" },
  { kind: "place", q: "jayanagar" },
  // Its worst case: a filter nothing matches (synthetic prices are 50-5,000), so a nearest-first read
  // finds nothing to stop at (ix_sd_price serves it, DEC-024).
  { kind: "place", q: "whitefield", extraParameters: { minPrice: "6000" } },
  // Filters almost nothing passes, as at launch when few providers are rated or verified, and a kind
  // filter (the read for the kind left out found nothing): uncapped nearest-first probes walked the
  // whole city for these (up to 5 s on 5 lakh documents, DEC-024).
  { kind: "place", q: "whitefield", extraParameters: { minRating: "5", verifiedOnly: "true" } },
  { kind: "place", q: "whitefield", extraParameters: { resultKinds: "PROVIDER" } },
  { kind: "browse", categoryId: "0193b000-0000-7000-8000-000000000021" }, // fans (a leaf)
  { kind: "browse", categoryId: "0193b000-0000-7000-8000-000000005082" }, // sports coaching group
  // Typed searches with no results, counted in search.zero_result_searches (ST-033, DEC-020): the
  // insert, its filters key and the "Could not count a search" guard are then measured. A word
  // nothing resembles reads the whole ladder to 50 km; a real query under a filter nothing meets
  // (synthetic prices are 50-5,000) is stored with MIN_PRICE.
  { kind: "zero", q: "zqxwvplk" },
  { kind: "zero", q: "ceiling fan", extraParameters: { minPrice: "6000" } },
];
export const queryKinds = [...new Set(queries.map((query) => query.kind))];

/**
 * Typed searches that find nothing at first, so other words are searched (DEC-110; design
 * Docs/design/BUG-007-second-look.md section 4): a mix of their own, for search-second-look.js, as the one
 * above has none and is kept stable. Each kind is named for what the second look does. `searchedFor` is what the
 * answer says it searched for instead; the scenario checks it before it measures. A query that names a category,
 * as "best plumber" does, finds that category's shops at the first look, whatever its other words.
 */
export const secondLookQueries = [
  // One more search, which finds something: a word put right, or one left out that nobody knows.
  { kind: "corrected", q: "carpentar urgently", searchedFor: "carpenter urgently" },
  { kind: "corrected", q: "electrisian urgently", searchedFor: "electrician urgently" },
  { kind: "left_out", q: "electrical urgently", searchedFor: "electrical" },
  { kind: "left_out", q: "lighting cheapest", searchedFor: "lighting" },
  // "best electrical" may be a shop's name, so it is tried first and finds nothing: two more searches.
  { kind: "shop", q: "best electrical shop", searchedFor: "electrical shop" },
  { kind: "shop", q: "best tile shop near koramangala", searchedFor: "tile shop" },
  // The catalog knows none of these words, only the titles of perf/data have them, so the offers' titles are asked which
  // they have (BUG-084): a question and one more search.
  { kind: "listed_words", q: "deluxe urgently", searchedFor: "deluxe" },
  { kind: "listed_words", q: "premium bestest", searchedFor: "premium" },
  // The worst case: a filter nothing meets, so all three searches read the whole ladder to 50 km.
  { kind: "nothing", q: "best plumber shop", extraParameters: { minPrice: "6000" } },
  { kind: "nothing", q: "best saree store", extraParameters: { minPrice: "6000" } },
];
export const secondLookKinds = [...new Set(secondLookQueries.map((query) => query.kind))];

/**
 * Searches for a product by its brand and model (ST-060 design §23.16 item 4), over the stocked shops of
 * perf/data/stocked-shops.sql, for search-models.js: a mix of their own, as the first above is kept stable.
 * `firstCard` is the offer an answer must start with; the scenario checks it before it measures.
 */
export const modelQueries = [
  // A fan that 3 in 10 shops with products sell, and a model only the largest shops have.
  { kind: "popular_model", q: "havells hs1200", firstCard: { brand: "Havells", model: "HS-1200" } },
  { kind: "rare_model", q: "crompton mx704", firstCard: { brand: "Crompton", model: "MX-704" } },
  { kind: "misspelt_brand", q: "havels hs1200", firstCard: { brand: "Havells", model: "HS-1200" } },
  { kind: "brand_alone", q: "havells" },
  { kind: "unsold_model", q: "havells zz9999" },
];
export const modelKinds = [...new Set(modelQueries.map((query) => query.kind))];

/**
 * What a visitor who turns on the web page's In stock only, Verified only or both sends (DEC-026
 * item 5; design note ST-035 section 4d), each named for the `filterSet` tag.
 */
export const filterSets = [
  { name: "stock", parameters: { inStockOnly: "true" } },
  { name: "verified", parameters: { verifiedOnly: "true" } },
  { name: "both", parameters: { inStockOnly: "true", verifiedOnly: "true" } },
];
export const filterSetNames = filterSets.map((filterSet) => filterSet.name);

/**
 * What a visitor who turns on Open now, Available now or both sends (ST-040 slice 2; design note
 * ST-040-slice2-search-hydration section 6), each named for the `filterSet` tag. Which share of
 * branches passes is run.sh's PERF_OPEN_PERCENT.
 */
export const availabilityFilterSets = [
  { name: "open", parameters: { openNow: "true" } },
  { name: "live", parameters: { liveStatus: "AVAILABLE" } },
  { name: "both", parameters: { openNow: "true", liveStatus: "AVAILABLE" } },
];
export const availabilityFilterSetNames = availabilityFilterSets.map((filterSet) => filterSet.name);

/**
 * The search's URL: the words or the category, the origin, the query's own parameters, then the
 * filters it doesn't already send (a parameter sent twice is refused with a 400, which would count
 * as an error of the load).
 */
export function searchUrlOf(baseUrl, query, origin, filterParameters = {}) {
  const what = query.q ? { q: query.q } : { categoryId: query.categoryId };
  const ownParameters = query.extraParameters || {};
  const addedFilters = Object.entries(filterParameters).filter(
    ([name]) => !(name in ownParameters),
  );
  const parameters = [
    ...Object.entries(what),
    ["lat", String(origin.lat)],
    ["lon", String(origin.lon)],
    ...Object.entries(ownParameters),
    ...addedFilters,
  ];
  const queryString = parameters
    .map(([name, value]) => `${name}=${encodeURIComponent(value)}`)
    .join("&");
  return `${baseUrl}/v1/search?${queryString}`;
}
