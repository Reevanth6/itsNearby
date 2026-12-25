import { beforeEach, describe, expect, it, vi } from "vitest";
import { apiOfferDetail, offerDetail } from "@/test/offer-detail";
import { branchId } from "@/test/profile";
import { offerDetailOf } from "./offer-detail";

// ST-066 design §4 (API-21.3): the answer checked field by field (CS-17).
beforeEach(() => {
  vi.spyOn(console, "warn").mockImplementation(() => undefined);
});

describe("an offer's answer", () => {
  it("keeps what the page shows", () => {
    expect(offerDetail({ price: { ...apiOfferDetail().price, mrp: 2999 } })).toMatchObject({
      title: "Ceiling fan",
      slug: "ceiling-fan",
      categoryId: "category-1",
      mrp: 2999,
      description: "Quiet and strong.",
      descriptionKn: null,
      attributes: new Map([
        ["fabric", "COTTON_SILK"],
        ["sweep", "1200"],
        ["remote", "true"],
      ]),
      serviceDetails: null,
      availability: null,
      branch: {
        id: branchId,
        slug: "sharma-hardware",
        name: "Sharma Hardware",
        localityName: "Jayanagar",
        isVerifiedProvider: true,
      },
    });
  });

  it.each([
    ["null", null],
    ["no title", apiOfferDetail({ title: "" })],
    ["no category", apiOfferDetail({ categoryId: undefined })],
    ["no branch", apiOfferDetail({ branch: undefined })],
    ["a branch without its id", apiOfferDetail({ branch: { name: "Sharma" } })],
    ["a branch without its name", apiOfferDetail({ branch: { id: branchId } })],
    ["an id that isn't one", apiOfferDetail({ id: "../x" })],
    ["a branch id that isn't one", apiOfferDetail({ branch: { id: "../x", name: "B" } })],
  ])("is refused with %s", (_name, body) => {
    expect(offerDetailOf(body)).toBeNull();
  });

  it("CAT-02.1: a quote has no MRP, and an MRP that isn't a price is none", () => {
    expect(offerDetail({ price: { type: "QUOTE", mrp: 10, freshness: "FRESH" } }).mrp).toBeNull();
    for (const mrp of ["10", 0, undefined])
      expect(offerDetail({ price: { ...apiOfferDetail().price, mrp } }).mrp).toBeNull();
  });

  it("a branch's slug, locality and badge are only what they can be", () => {
    const branch = { id: branchId, name: "B", slug: "../x", isVerifiedProvider: "yes" };
    expect(offerDetail({ branch }).branch).toEqual({
      id: branchId,
      name: "B",
      slug: null,
      localityName: null,
      isVerifiedProvider: false,
    });
  });

  it.each([undefined, "x", { a: null, b: {}, c: "" }])("no details from %j", (attributes) => {
    expect(offerDetail({ attributes }).attributes.size).toBe(0);
  });

  it("keeps each batch that can be read, and leaves out the rest", () => {
    const batch = { days: ["MON"], startTime: "18:00", endTime: "19:00" };
    const batches = [
      { ...batch, ageGroup: "ADULTS", level: "BEGINNER", note: "Bring a mat" },
      batch,
      "x",
      { ...batch, days: [] },
      { ...batch, days: [7] },
      { ...batch, days: undefined },
      { ...batch, startTime: "25:00" },
      { ...batch, endTime: null },
    ];
    expect(offerDetail({ batches }).batches).toEqual([
      { ...batch, ageGroup: "ADULTS", level: "BEGINNER", note: "Bring a mat" },
      { ...batch, ageGroup: null, level: null, note: null },
    ]);
    expect(offerDetail({ batches: undefined }).batches).toEqual([]);
  });

  it("a service has when its details were confirmed, if that can be read", () => {
    const confirmed = { confirmedAt: "2026-12-01T00:00:00Z", freshness: "FRESH" };
    expect(offerDetail({ serviceDetails: confirmed }).serviceDetails).toEqual(confirmed);
    expect(offerDetail({ serviceDetails: { freshness: "OLD" } }).serviceDetails).toBeNull();
  });
});
