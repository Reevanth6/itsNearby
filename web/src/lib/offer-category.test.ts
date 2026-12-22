import { afterEach, describe, expect, it, vi } from "vitest";
import { offerCategoryOf, readOfferCategory } from "./offer-category";

const limit = vi.hoisted(() => ({ ms: 0 }));
vi.mock("./timeout", () => ({
  timeoutSignal: (ms: number) => {
    limit.ms = ms;
    return new AbortController().signal;
  },
}));

const profile = {
  allowedPriceTypes: ["QUOTE", "FIXED", "BARTER"],
  isStockTracked: true,
  areBatchesAllowed: false,
  isDirectoryOnly: false,
  isRestricted: false,
};

const fabric = {
  key: "fabric",
  dataType: "ENUM",
  unit: null,
  enumValues: ["COTTON", "SILK"],
  enumOptions: [
    { value: "COTTON", label: "Cotton" },
    { value: "SILK", label: null },
  ],
  isRequired: true,
  isIdentity: true,
  label: "Fabric",
};

const sweep = { ...fabric, key: "sweep", dataType: "UNIT_NUMBER", unit: "mm", enumOptions: null };

const body = {
  id: "fans",
  slug: "fans",
  name: "Fans",
  kind: "PRODUCT",
  ancestors: [{ id: "home", slug: "home", name: "Home" }],
  profile,
  attributes: [fabric, sweep],
};

const json = (value: unknown, status = 200) =>
  new Response(JSON.stringify(value), { status, headers: { "Content-Type": "application/json" } });

describe("readOfferCategory (design §41.10, S-90)", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("reads the category in the page's language, without the session", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json(body));
    vi.stubGlobal("fetch", fetchMock);

    const read = await readOfferCategory("c 1", "kn");

    expect(read.status).toBe("found");
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5080/v1/categories/c%201?lang=kn", {
      signal: expect.any(AbortSignal),
    });
    expect(limit.ms).toBe(5_000);
  });

  it.each([
    ["a 404 as gone", json({}, 404), { status: "gone" }],
    ["another error as unavailable", json({}, 503), { status: "unavailable" }],
    ["an answer of another shape as unavailable", json({ id: 1 }), { status: "unavailable" }],
  ])("reads %s", async (_, response, read) => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(response));

    expect(await readOfferCategory("fans", "en")).toEqual(read);
  });

  it("reads an unreachable API as unavailable", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("offline")));

    expect(await readOfferCategory("fans", "en")).toEqual({ status: "unavailable" });
  });
});

describe("offerCategoryOf: copied by the definitions (S-90, S-95)", () => {
  it("keeps the path, the rules in 01 §5.2's order, and each attribute's fields", () => {
    expect(offerCategoryOf(body)).toEqual({
      id: "fans",
      name: "Fans",
      kind: "PRODUCT",
      path: ["Home", "Fans"],
      rules: {
        allowedPriceTypes: ["FIXED", "QUOTE"],
        isStockTracked: true,
        areBatchesAllowed: false,
        isDirectoryOnly: false,
        isRestricted: false,
      },
      attributes: [
        {
          key: "fabric",
          kind: "ENUM",
          label: "Fabric",
          unit: null,
          isRequired: true,
          isIdentity: true,
          choices: [
            { value: "COTTON", label: "Cotton" },
            { value: "SILK", label: null },
          ],
        },
        {
          key: "sweep",
          kind: "UNIT_NUMBER",
          label: "Fabric",
          unit: "mm",
          isRequired: true,
          isIdentity: true,
          choices: [],
        },
      ],
      skipped: 0,
    });
  });

  it.each([
    ["a type it doesn't know", { ...sweep, dataType: "DATE" }],
    ["a label that isn't text", { ...sweep, label: { html: "<b>" } }],
    ["a key that isn't text", { ...sweep, key: ["__proto__"] }],
    ["a flag that isn't a boolean", { ...sweep, isRequired: "yes" }],
    ["a unit that isn't text", { ...sweep, unit: 5 }],
    ["an ENUM without options", { ...fabric, enumOptions: [] }],
    ["an ENUM whose options aren't a list", { ...fabric, enumOptions: null }],
    ["an ENUM option without a code", { ...fabric, enumOptions: [{ label: "Cotton" }] }],
    [
      "an ENUM option whose label isn't text",
      { ...fabric, enumOptions: [{ value: "A", label: 1 }] },
    ],
    ["an attribute that isn't an object", "fabric"],
  ])("drops and counts %s", (_, attribute) => {
    const category = offerCategoryOf({ ...body, attributes: [attribute, sweep] });

    expect(category?.attributes.map((item) => item.key)).toEqual(["sweep"]);
    expect(category?.skipped).toBe(1);
  });

  it.each([
    ["no id", { ...body, id: 7 }],
    ["no name", { ...body, name: null }],
    ["a kind it doesn't know", { ...body, kind: "PLACE" }],
    ["a kind that isn't text", { ...body, kind: 1 }],
    ["no profile", { ...body, profile: null }],
    ["price types that aren't a list", { ...body, profile: { ...profile, allowedPriceTypes: 1 } }],
    ["a flag that isn't a boolean", { ...body, profile: { ...profile, isRestricted: "no" } }],
    ["ancestors that aren't a list", { ...body, ancestors: {} }],
    ["an ancestor without a name", { ...body, ancestors: [{ id: "home" }] }],
    ["an ancestor that isn't an object", { ...body, ancestors: ["Home"] }],
    ["attributes that aren't a list", { ...body, attributes: {} }],
    ["not an object", "Fans"],
  ])("refuses an answer with %s", (_, answer) => {
    expect(offerCategoryOf(answer)).toBeNull();
  });
});
