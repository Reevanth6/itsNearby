// The searches of the perf mixes (perf/k6/lib/search-queries.js imports nothing of k6's, so Node can
// run it): the URL search sends, the filters search-filters adds (DEC-026 item 5; design note
// ST-035 section 4d), and the searches that look again (DEC-110).
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  availabilityFilterSets,
  filterSets,
  queries,
  searchUrlOf,
  secondLookKinds,
  secondLookQueries,
} from "../k6/lib/search-queries.js";
import { planPassIterations } from "../k6/lib/profiles.js";

const baseUrl = "http://api:8080";
const koramangala = { lat: 12.9352, lon: 77.6245 };

describe("searchUrlOf", () => {
  it("sends the words or the category, the origin and the query's own parameters, in that order", () => {
    const placeWithFilters = queries.find((query) => query.extraParameters?.verifiedOnly);
    assert.equal(
      searchUrlOf(baseUrl, placeWithFilters, koramangala),
      `${baseUrl}/v1/search?q=whitefield&lat=12.9352&lon=77.6245&minRating=5&verifiedOnly=true`,
    );
    const browse = queries.find((query) => query.kind === "browse");
    assert.equal(
      searchUrlOf(baseUrl, browse, koramangala),
      `${baseUrl}/v1/search?categoryId=${browse.categoryId}&lat=12.9352&lon=77.6245`,
    );
    assert.equal(
      searchUrlOf(baseUrl, { q: "ಕೊಳಾಯಿ" }, koramangala),
      `${baseUrl}/v1/search?q=%E0%B2%95%E0%B3%8A%E0%B2%B3%E0%B2%BE%E0%B2%AF%E0%B2%BF&lat=12.9352&lon=77.6245`,
    );
  });

  it("adds a filter set after them", () => {
    const both = filterSets.find((filterSet) => filterSet.name === "both");
    assert.equal(
      searchUrlOf(baseUrl, { q: "plumber" }, koramangala, both.parameters),
      `${baseUrl}/v1/search?q=plumber&lat=12.9352&lon=77.6245&inStockOnly=true&verifiedOnly=true`,
    );
  });

  it("adds Open now and Available now as the API reads them (ST-040 slice 2)", () => {
    const both = availabilityFilterSets.find((filterSet) => filterSet.name === "both");
    assert.equal(
      searchUrlOf(baseUrl, { q: "plumber" }, koramangala, both.parameters),
      `${baseUrl}/v1/search?q=plumber&lat=12.9352&lon=77.6245&openNow=true&liveStatus=AVAILABLE`,
    );
  });

  it("never sends a parameter twice, which the API refuses with a 400, for any query and set", () => {
    for (const query of [...queries, ...secondLookQueries])
      for (const filterSet of [{ parameters: {} }, ...filterSets, ...availabilityFilterSets]) {
        const url = new URL(searchUrlOf(baseUrl, query, koramangala, filterSet.parameters));
        const names = [...url.searchParams.keys()];
        assert.deepEqual(names, [...new Set(names)], url.href);
        for (const [name, value] of Object.entries(filterSet.parameters))
          assert.equal(url.searchParams.get(name), value, url.href);
      }
  });
});

describe("secondLookQueries", () => {
  it("say what is searched for instead, but for those that find nothing", () => {
    for (const { kind, q, searchedFor } of secondLookQueries) {
      assert.equal(searchedFor === undefined, kind === "nothing", q);
      assert.notEqual(searchedFor, q);
    }
  });

  it("are typed words, in one plan pass, of kinds the search mix doesn't have", () => {
    assert.ok(secondLookQueries.every((query) => query.q));
    assert.ok(secondLookQueries.length <= planPassIterations);
    const searchKinds = new Set(queries.map((query) => query.kind));
    assert.deepEqual(
      secondLookKinds.filter((kind) => searchKinds.has(kind)),
      [],
    );
  });
});
