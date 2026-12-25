import { describe, expect, it } from "vitest";
import {
  cleanQuery,
  EMPTY_SEARCH,
  hasFilter,
  hasSomethingToSearch,
  readSearchState,
  withArea,
  withNewQuery,
  withOfferedCategory,
  writeSearchState,
  type SearchState,
} from "./search-url";

const CATEGORY_ID = "0193b000-0000-7000-8000-000000000011";
const LOCALITY_ID = "0193a000-0000-7000-8000-000000000001";

const read = (query: string) => readSearchState(new URLSearchParams(query));

const everything: SearchState = {
  q: "ceiling fan",
  queryPlace: "OFF",
  origin: { lat: 12.935, lon: 77.624 },
  radiusKm: 10,
  categoryId: CATEGORY_ID,
  priceTypes: ["FIXED", "HOURLY"],
  minPriceInr: 500,
  maxPriceInr: 2500,
  minRating: 4,
  verifiedOnly: true,
  openNow: true,
  sort: "PRICE_LOW",
};

describe("the results URL is the search (SCR-WC-02, SRCH-06, DEC-026)", () => {
  it("writes every part in one order, under the API's names and r for the radius", () => {
    expect(writeSearchState(everything)).toBe(
      "q=ceiling+fan&queryPlace=OFF&lat=12.935&lon=77.624&r=10" +
        `&categoryId=${CATEGORY_ID}&priceType=FIXED%2CHOURLY` +
        "&minPrice=500&maxPrice=2500&minRating=4&verifiedOnly=true&openNow=true&sort=PRICE_LOW",
    );
  });

  it("reads Verified only from true alone; off is the parameter left out (DEC-026 item 5)", () => {
    expect(read("q=fan&verifiedOnly=true").state.verifiedOnly).toBe(true);
    for (const sent of ["false", "1", "TRUE", ""]) {
      expect(read(`q=fan&verifiedOnly=${sent}`), sent).toEqual({
        state: { ...EMPTY_SEARCH, q: "fan" },
        invalid: ["verifiedOnly"],
      });
    }
    expect(read("q=fan&verifiedOnly=true&verifiedOnly=true").invalid).toEqual(["verifiedOnly"]);
    expect(writeSearchState({ ...EMPTY_SEARCH, q: "fan", verifiedOnly: false })).toBe("q=fan");
  });

  it("reads back what it wrote, with nothing to complain about", () => {
    expect(read(writeSearchState(everything))).toEqual({ state: everything, invalid: [] });
  });

  it("leaves out what is not set: Auto radius, relevance order, no filters", () => {
    expect(writeSearchState({ ...EMPTY_SEARCH, q: "plumber" })).toBe("q=plumber");
    expect(writeSearchState(EMPTY_SEARCH)).toBe("");
    expect(read("")).toEqual({ state: EMPTY_SEARCH, invalid: [] });
  });

  it("gives a search written another way its one form, without complaint", () => {
    const { state, invalid } = read(
      "sort=RELEVANCE&priceType=HOURLY,FIXED&lon=77.62449&lat=12.93512&r=05&q=fan",
    );

    expect(invalid).toEqual([]);
    expect(writeSearchState(state)).toBe(
      "q=fan&lat=12.935&lon=77.624&r=5&priceType=FIXED%2CHOURLY",
    );
  });

  it("keeps the choice about the place in the words: OFF or an offered id (DEC-026 item 4)", () => {
    expect(read(`q=fan&queryPlace=${LOCALITY_ID.toUpperCase()}`)).toEqual({
      state: { ...EMPTY_SEARCH, q: "fan", queryPlace: LOCALITY_ID },
      invalid: [],
    });
    expect(read("q=fan&queryPlace=near")).toEqual({
      state: { ...EMPTY_SEARCH, q: "fan" },
      invalid: ["queryPlace"],
    });
  });

  it("writes the choice about the place in the words only with words", () => {
    const browse: SearchState = { ...EMPTY_SEARCH, categoryId: CATEGORY_ID, queryPlace: "OFF" };

    expect(writeSearchState(browse)).toBe(`categoryId=${CATEGORY_ID}`);
  });

  it("writes a category id in lower case", () => {
    expect(read(`categoryId=${CATEGORY_ID.toUpperCase()}`).state.categoryId).toBe(CATEGORY_ID);
  });
});

describe("a parameter the page can't use never reaches the search", () => {
  it.each([
    ["an unknown parameter", "q=fan&utm_source=mail", ["utm_source"]],
    ["a repeated parameter", "q=fan&r=5&r=10", ["r"]],
    ["a radius that is not offered", "q=fan&r=7", ["r"]],
    ["a radius that is not a number", "q=fan&r=near", ["r"]],
    ["a radius with too many digits", "q=fan&r=010", ["r"]],
    ["a latitude without a longitude", "q=fan&lat=12.9", ["lat"]],
    ["a longitude without a latitude", "q=fan&lon=77.6", ["lon"]],
    ["a point that is not numbers", "q=fan&lat=north&lon=77.6", ["lat", "lon"]],
    ["a point that is not on Earth", "q=fan&lat=91&lon=77.6", ["lat", "lon"]],
    ["a longitude past the date line", "q=fan&lat=12.9&lon=180.5", ["lat", "lon"]],
    ["a point with a repeated half", "q=fan&lat=12.9&lon=77.6&lon=77.7", ["lat", "lon"]],
    ["a category that is not an id", "q=fan&categoryId=plumbing", ["categoryId"]],
    ["a price type the API doesn't know", "q=fan&priceType=FIXED,FREE", ["priceType"]],
    ["a price type named twice", "q=fan&priceType=FIXED,FIXED", ["priceType"]],
    ["an empty price type", "q=fan&priceType=", ["priceType"]],
    ["a price that is not whole rupees", "q=fan&minPrice=99.5", ["minPrice"]],
    ["a negative price", "q=fan&maxPrice=-1", ["maxPrice"]],
    ["a price over 1 crore", "q=fan&maxPrice=10000001", ["maxPrice"]],
    ["a least price above the most", "q=fan&minPrice=900&maxPrice=100", ["maxPrice", "minPrice"]],
    ["a rating that is not offered", "q=fan&minRating=5", ["minRating"]],
    ["a sort the API doesn't know", "q=fan&sort=RATING", ["sort"]],
  ])("%s is named and left out", (_case, query, named) => {
    const { state, invalid } = read(query);

    expect(invalid).toEqual(named);
    expect(writeSearchState(state)).toBe("q=fan");
  });

  it("keeps the valid parameters beside an invalid one", () => {
    const { state, invalid } = read("q=fan&r=7&minPrice=100&maxPrice=10000000&minRating=3");

    expect(invalid).toEqual(["r"]);
    expect(state).toMatchObject({ minPriceInr: 100, maxPriceInr: 10_000_000, minRating: 3 });
  });

  it("uses neither value of a repeated query: which one was meant can't be told", () => {
    expect(read("q=fan&q=light")).toEqual({ state: EMPTY_SEARCH, invalid: ["q"] });
  });

  it("names nothing twice", () => {
    expect(read("x=1&x=2&lat=a&lat=b").invalid).toEqual(["lat", "x"]);
  });
});

describe("a query is cleaned as the API cleans it (01 §3.2 step 1)", () => {
  it("takes control characters out and trims", () => {
    expect(cleanQuery("  plum\u0000ber\n ")).toBe("plumber");
    expect(read("q=%00%0A").state.q).toBe("");
  });

  it("cuts to 200 UTF-16 code units on a whole character", () => {
    // Each ಕಿ is a letter and its vowel sign: 2 code units that must stay together.
    const kannada = "ಕಿ".repeat(100) + "ಕಿ";

    expect(cleanQuery(kannada)).toBe("ಕಿ".repeat(100));
    expect(cleanQuery("a".repeat(199) + "ಕಿ")).toBe("a".repeat(199));
  });

  it("doesn't end in a space after the cut", () => {
    expect(cleanQuery("a".repeat(199) + " b")).toBe("a".repeat(199));
  });

  it("changes nothing in a clean query, so cleaning a URL can't loop", () => {
    const once = writeSearchState(read("q=%20silk%00%20saree%20&lat=12.93512&lon=77.6").state);

    expect(once).toBe("q=silk+saree&lat=12.935&lon=77.6");
    expect(writeSearchState(read(once).state)).toBe(once);
  });
});

describe("what a change keeps", () => {
  it("a search needs a query or a category", () => {
    expect(hasSomethingToSearch(EMPTY_SEARCH)).toBe(false);
    expect(hasSomethingToSearch({ ...EMPTY_SEARCH, q: "fan" })).toBe(true);
    expect(hasSomethingToSearch({ ...EMPTY_SEARCH, categoryId: CATEGORY_ID })).toBe(true);
  });

  it("a new area drops the chosen radius and keeps the rest (SRCH-LOC-03.2)", () => {
    expect(withArea(everything, { lat: 12.97161, lon: 77.59459 })).toEqual({
      ...everything,
      origin: { lat: 12.972, lon: 77.595 },
      radiusKm: null,
    });
  });

  it("a new query keeps the origin and the radius, and starts without the filters", () => {
    expect(withNewQuery(everything, " silk saree ")).toEqual({
      ...EMPTY_SEARCH,
      q: "silk saree",
      origin: everything.origin,
      radiusKm: 10,
    });
  });

  it("an offered category keeps the origin and the radius, in place of the words", () => {
    // DEC-026 item 12: "Did you mean" a category is another search from the same place.
    expect(withOfferedCategory({ ...everything, categoryId: null }, CATEGORY_ID)).toEqual({
      ...EMPTY_SEARCH,
      categoryId: CATEGORY_ID,
      origin: everything.origin,
      radiusKm: 10,
    });
  });
});

describe("whether a filter may be why nothing is found (ST-113)", () => {
  it.each([
    { categoryId: "0193b000-0000-7000-8000-000000000011" },
    { priceTypes: ["FIXED"] as const },
    { minPriceInr: 100 },
    { maxPriceInr: 500 },
    { minRating: 4 as const },
    { verifiedOnly: true },
    { openNow: true },
  ])("%j is a filter", (filter) => {
    expect(hasFilter({ ...EMPTY_SEARCH, q: "bike on rent", ...filter })).toBe(true);
  });

  it("how far to look, the place and the order aren't", () => {
    const state: SearchState = {
      ...EMPTY_SEARCH,
      q: "bike on rent",
      origin: { lat: 12.935, lon: 77.624 },
      radiusKm: 5,
      sort: "DISTANCE",
    };
    expect(hasFilter(state)).toBe(false);
  });
});
