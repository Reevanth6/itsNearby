import { describe, expect, it } from "vitest";
import { aProviderBranch } from "./branch-fixtures";
import {
  addressProblems,
  addressTextOf,
  addressValuesOf,
  EMPTY_ADDRESS,
  hasProblems,
  hasPublicPoint,
  isSameAddress,
  locationRefusalLine,
  lookupKeyOf,
  nameProblems,
  nameValuesOf,
  privateAddressOf,
  questionOf,
  serverProblems,
  type AddressValues,
} from "./branch-form";

// ST-053 slice c1 (design §33.3): the branch forms' values and checks, before anything is sent.

const shop: AddressValues = {
  line1: " 12, 4th Block ",
  line2: "",
  landmark: " Near the temple ",
  pincode: " 560011 ",
  locality: { id: "loc-1", name: "Jayanagar" },
};

describe("the branch forms' values", () => {
  it("tells a shop's types from the service-area one", () => {
    expect(["STOREFRONT", "HYBRID", "SERVICE_AREA_ONLY"].map(hasPublicPoint)).toEqual([
      true,
      true,
      false,
    ]);
  });

  it("starts the names from the branch, an absent Kannada one as empty", () => {
    expect(nameValuesOf(aProviderBranch())).toEqual({ name: "Jayanagar", nameKn: "" });
    expect(nameValuesOf(aProviderBranch({ nameKn: "ಜಯನಗರ" })).nameKn).toBe("ಜಯನಗರ");
  });

  it("starts a shop's address from its saved text, the locality in the page's language", () => {
    expect(addressValuesOf(aProviderBranch(), "en")).toEqual({
      line1: "12, 4th Block",
      line2: "",
      landmark: "",
      pincode: "560011",
      locality: { id: "loc-1", name: "Jayanagar" },
    });
    expect(addressValuesOf(aProviderBranch(), "kn").locality?.name).toBe("ಜಯನಗರ");
    const englishOnly = aProviderBranch({
      locality: { id: "l", name: "Indiranagar", nameKn: null },
    });
    expect(addressValuesOf(englishOnly, "kn").locality?.name).toBe("Indiranagar");
  });

  it("§33.10 item 1: starts with no locality when the API names none, or has none", () => {
    const previous = aProviderBranch();
    Reflect.deleteProperty(previous, "locality");
    expect(addressValuesOf(previous, "en").locality).toBeNull();
    const none = aProviderBranch({ publicLocation: null, pincode: null, locality: null });
    expect(addressValuesOf(none, "en")).toEqual(EMPTY_ADDRESS);
  });

  it("starts a private address from its lines", () => {
    const branch = aProviderBranch({
      locationType: "SERVICE_AREA_ONLY",
      publicLocation: null,
      pincode: null,
      privateAddress: { line1: "2nd Cross", line2: "Flat 4", landmark: "Park", pincode: "560034" },
    });
    expect(addressValuesOf(branch, "en")).toMatchObject({
      line1: "2nd Cross",
      line2: "Flat 4",
      landmark: "Park",
      pincode: "560034",
    });
    const bare = {
      ...branch,
      privateAddress: { line1: "2nd Cross", line2: null, landmark: null, pincode: "560034" },
    };
    expect(addressValuesOf(bare, "en")).toMatchObject({ line2: "", landmark: "" });
  });

  it("joins a shop's address as the API does, and asks about it trimmed", () => {
    expect(addressTextOf(shop)).toBe("12, 4th Block, Near the temple");
    expect(addressTextOf({ ...shop, landmark: " " })).toBe("12, 4th Block");
    expect(questionOf(shop)).toEqual({
      line1: "12, 4th Block",
      landmark: "Near the temple",
      localityId: "loc-1",
      pincode: "560011",
    });
    expect(questionOf({ ...shop, landmark: "" }).landmark).toBeNull();
  });

  it("keys a look-up on what it asked, so a changed address needs another", () => {
    expect(lookupKeyOf(shop)).toBe(lookupKeyOf({ ...shop, line1: "12, 4th Block" }));
    expect(lookupKeyOf(shop)).not.toBe(lookupKeyOf({ ...shop, pincode: "560012" }));
    expect(lookupKeyOf(shop)).not.toBe(lookupKeyOf({ ...shop, locality: null }));
  });

  it("S-58: a private address has lines and a pincode only, blanks as none", () => {
    expect(privateAddressOf({ ...shop, line2: " Flat 4 " })).toEqual({
      line1: "12, 4th Block",
      line2: "Flat 4",
      landmark: "Near the temple",
      pincode: "560011",
    });
    expect(privateAddressOf({ ...shop, landmark: " " })).toMatchObject({
      line2: null,
      landmark: null,
    });
  });

  it("compares addresses field by field, the locality by id", () => {
    expect(isSameAddress(shop, { ...shop, locality: { id: "loc-1", name: "other" } })).toBe(true);
    for (const change of [
      { line1: "x" },
      { line2: "x" },
      { landmark: "x" },
      { pincode: "x" },
      { locality: null },
    ]) {
      expect(isSameAddress(shop, { ...shop, ...change }), JSON.stringify(change)).toBe(false);
    }
  });
});

describe("the branch forms' checks", () => {
  it("wants a name of 2 to 120 characters and a Kannada name of at most 120", () => {
    expect(nameProblems({ name: " Jayanagar ", nameKn: "" }, "en")).toEqual({});
    expect(nameProblems({ name: " J ", nameKn: "" }, "en")).toEqual({
      name: "Use 2 to 120 characters.",
    });
    expect(nameProblems({ name: "J".repeat(121), nameKn: "ಜ".repeat(121) }, "en")).toEqual({
      name: "Use 2 to 120 characters.",
      nameKn: "Use at most 120 characters.",
    });
    expect(nameProblems({ name: "J".repeat(120), nameKn: "ಜ".repeat(120) }, "en")).toEqual({});
  });

  it("wants line 1, short lines, a Bengaluru pincode and a locality", () => {
    expect(addressProblems(shop, "en")).toEqual({});
    expect(addressProblems(EMPTY_ADDRESS, "en")).toEqual({
      line1: "Enter this.",
      pincode: "Enter a Bengaluru pincode (560xxx or 562xxx).",
      locality: "Choose the locality.",
    });
    const long = "x".repeat(121);
    expect(addressProblems({ ...shop, line1: long, line2: long, landmark: long }, "en")).toEqual({
      line1: "Use at most 120 characters.",
      line2: "Use at most 120 characters.",
      landmark: "Use at most 120 characters.",
    });
    for (const pincode of ["562001", "560000"]) {
      expect(addressProblems({ ...shop, pincode }, "en")).toEqual({});
    }
    for (const pincode of ["561001", "56001", "5600111", "abcdef"]) {
      expect(addressProblems({ ...shop, pincode }, "en"), pincode).toHaveProperty("pincode");
    }
  });

  it("says whether there are problems", () => {
    expect(hasProblems({})).toBe(false);
    expect(hasProblems({ name: "x" })).toBe(true);
  });

  it("puts the API's field errors under the form's fields", () => {
    const fields = [
      { field: "name", code: "contact_details_not_allowed" },
      { field: "nameKn", code: "invalid" },
      { field: "publicLocation.addressText", code: "too_long" },
      { field: "other", code: "invalid" },
    ];
    expect(serverProblems(fields, "en")).toEqual({
      name: "Remove phone numbers, emails and chat links – add them as contacts instead.",
      nameKn:
        "This has hidden characters, which often come with copied text. Please type it again.",
      line1: "Check this field.",
      other: "Check this field.",
    });
  });

  it("says the location refusals the API names, and leaves the rest to the page", () => {
    const line = (refusal: Parameters<typeof locationRefusalLine>[0]) =>
      locationRefusalLine(refusal, "en");
    expect(line({ status: "refused", code: "location_accuracy_too_low" })).toBe(
      "Move closer to your shop entrance and try again.",
    );
    expect(line({ status: "refused", code: "coverage_outside_service_region" })).toBe(
      "Outside Bengaluru service area",
    );
    expect(line({ status: "refused", code: "branch_limit_reached" })).toMatch(/Archive one/);
    expect(line({ status: "refused", code: "other" })).toBeNull();
    expect(line({ status: "rate-limited", retryAfterSeconds: null })).toMatch(/today's address/);
    expect(line({ status: "lookup-down" })).toMatch(/can't be checked/);
    expect(line({ status: "conflict" })).toBeNull();
  });
});
