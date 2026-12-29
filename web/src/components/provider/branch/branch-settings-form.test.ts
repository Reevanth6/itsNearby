import { describe, expect, it } from "vitest";
import type { ServiceArea } from "@/lib/branches-api";
import type { Choice } from "@/lib/location";
import {
  areaLocalityOf,
  areaProblems,
  areasOf,
  areaValuesOf,
  contactProblems,
  contactsOf,
  contactValuesOf,
  hasDrawnArea,
  isSameArea,
  isSameContacts,
  phoneNumberOf,
  withEmail,
  withoutPhone,
  withPhoneAdded,
  type ContactValues,
} from "./branch-settings-form";

// ST-053 slice c2 (design §33.3, §33.10 item 6; API-40.8, 40.9): the service area's and the
// contacts' values and checks, as the API's rules (`ServiceAreaRules`, `BranchContactRules`).

const radius: ServiceArea = {
  kind: "RADIUS",
  radiusKm: 5,
  localityIds: null,
  aroundLocalityId: "loc-1",
};
const listed: ServiceArea = {
  kind: "LOCALITIES",
  radiusKm: null,
  localityIds: ["loc-2", "loc-3"],
  aroundLocalityId: null,
  localities: [{ id: "loc-2", name: "Koramangala", nameKn: "ಕೋರಮಂಗಲ" }, null as never],
};
const drawn: ServiceArea = {
  kind: "POLYGON",
  radiusKm: null,
  localityIds: null,
  aroundLocalityId: null,
};

describe("the service area's values", () => {
  it("starts from the saved radius and localities, named in the page's language", () => {
    const branch = { serviceAreas: [radius, listed, drawn] };
    expect(areaValuesOf(branch, "kn")).toEqual({
      radiusKm: "5",
      localities: [
        { id: "loc-2", name: "ಕೋರಮಂಗಲ" },
        { id: "loc-3", name: null },
      ],
    });
    expect(areaValuesOf(branch, "en").localities[0]).toEqual({ id: "loc-2", name: "Koramangala" });
    const english = { ...listed, localities: [{ id: "loc-2", name: "Koramangala", nameKn: null }] };
    expect(areaValuesOf({ serviceAreas: [english] }, "kn").localities[0].name).toBe("Koramangala");
  });

  it("starts empty with no areas, and unnamed when the API sent no names", () => {
    expect(areaValuesOf({ serviceAreas: [] }, "en")).toEqual({ radiusKm: "", localities: [] });
    const unnamed = { ...listed, localities: undefined };
    expect(areaValuesOf({ serviceAreas: [unnamed] }, "en").localities).toEqual([
      { id: "loc-2", name: null },
      { id: "loc-3", name: null },
    ]);
    const noIds = { ...listed, localityIds: null };
    expect(areaValuesOf({ serviceAreas: [noIds, { ...radius, radiusKm: null }] }, "en")).toEqual({
      radiusKm: "",
      localities: [],
    });
  });

  it("M1: knows a drawn area", () => {
    expect(hasDrawnArea({ serviceAreas: [radius, drawn] })).toBe(true);
    expect(hasDrawnArea({ serviceAreas: [radius] })).toBe(false);
  });

  it("sends a radius, the localities, or both, one area of each kind", () => {
    const localities = [{ id: "loc-2", name: "Koramangala" }];
    expect(areasOf({ radiusKm: " 5 ", localities })).toEqual([
      { kind: "RADIUS", radiusKm: 5 },
      { kind: "LOCALITIES", localityIds: ["loc-2"] },
    ]);
    expect(areasOf({ radiusKm: "", localities })).toEqual([
      { kind: "LOCALITIES", localityIds: ["loc-2"] },
    ]);
    expect(areasOf({ radiusKm: "2.5", localities: [] })).toEqual([
      { kind: "RADIUS", radiusKm: 2.5 },
    ]);
  });

  it("is the same with the same radius and localities, in order", () => {
    const one = { radiusKm: "5", localities: [{ id: "a", name: "A" }] };
    expect(isSameArea(one, { radiusKm: " 5", localities: [{ id: "a", name: null }] })).toBe(true);
    expect(isSameArea(one, { ...one, radiusKm: "6" })).toBe(false);
    expect(isSameArea(one, { ...one, localities: [] })).toBe(false);
  });
});

describe("a search's choice as an area locality", () => {
  const base = { point: { lat: 12.93, lon: 77.62 }, chosenAt: "2026-12-21T10:00:00Z" };
  it("takes a locality's choice with its id and name", () => {
    const choice: Choice = {
      ...base,
      source: "LOCALITY",
      localityId: "loc-2",
      label: "Koramangala",
    };
    expect(areaLocalityOf(choice)).toEqual({ id: "loc-2", name: "Koramangala" });
  });

  it("takes no other choice, and no locality without an id", () => {
    const current: Choice = {
      ...base,
      source: "CURRENT",
      localityId: "loc-2",
      isApproximate: false,
      isInServiceRegion: true,
    };
    expect(areaLocalityOf(current)).toBeNull();
    const unnamed: Choice = { ...base, source: "LOCALITY", localityId: null, label: "Somewhere" };
    expect(areaLocalityOf(unnamed)).toBeNull();
  });
});

describe("the service area's checks", () => {
  const none = { radiusKm: "", localities: [] };
  const some = (count: number) =>
    Array.from({ length: count }, (_, at) => ({ id: `loc-${at}`, name: `L${at}` }));

  const listed = {
    kind: "LOCALITIES",
    radiusKm: null,
    localityIds: ["loc-2"],
    aroundLocalityId: null,
  };
  const on = (locationType: string, isListing = false) => ({
    locationType,
    serviceAreas: isListing ? [listed] : [],
  });

  it("needs a distance, where localities can't be chosen yet (BUG-025)", () => {
    expect(areaProblems(none, on("SERVICE_AREA_ONLY"), "en")).toEqual({
      radiusKm: "Enter a distance from 2 to 25 km.",
    });
  });

  it("needs a distance or a locality, for a branch that lists some", () => {
    expect(areaProblems(none, on("HYBRID", true), "en")).toEqual({
      radiusKm: "Choose a distance, localities, or both.",
    });
  });

  it.each([
    ["HYBRID", "1", undefined],
    ["HYBRID", "0.9", "Enter a distance from 1 to 25 km."],
    ["SERVICE_AREA_ONLY", "1.9", "Enter a distance from 2 to 25 km."],
    ["SERVICE_AREA_ONLY", "2", undefined],
    ["HYBRID", "25", undefined],
    ["HYBRID", "25.1", "Enter a distance from 1 to 25 km."],
    ["HYBRID", "five", "Enter a distance from 1 to 25 km."],
  ])("for a %s branch, a radius of %s km: %s", (type, radiusKm, problem) => {
    expect(areaProblems({ radiusKm, localities: [] }, on(type), "en").radiusKm).toBe(problem);
  });

  it("takes up to 30 localities", () => {
    expect(areaProblems({ radiusKm: "", localities: some(30) }, on("HYBRID", true), "en")).toEqual(
      {},
    );
    expect(areaProblems({ radiusKm: "", localities: some(31) }, on("HYBRID", true), "en")).toEqual({
      localities: "Choose up to 30 localities.",
    });
  });
});

const values = (overrides: Partial<ContactValues> = {}): ContactValues => ({
  phones: ["9876543210"],
  primaryPhone: 0,
  whatsApp: null,
  email: "",
  isEmailPublic: false,
  ...overrides,
});

describe("the contacts' values", () => {
  it("starts from the saved phones, WhatsApp and email", () => {
    const contacts = [
      { kind: "PHONE", value: "+919876543210", isPrimary: false, isPublic: true },
      { kind: "PHONE", value: "+918012345678", isPrimary: true, isPublic: true },
      { kind: "WHATSAPP", value: "+918012345678", isPrimary: true, isPublic: true },
      { kind: "EMAIL", value: "meera@example.in", isPrimary: true, isPublic: true },
    ];
    expect(contactValuesOf({ contacts })).toEqual({
      phones: ["9876543210", "8012345678"],
      primaryPhone: 1,
      whatsApp: 1,
      email: "meera@example.in",
      isEmailPublic: true,
    });
  });

  it("starts with one empty phone, none primary marked, and the email unticked", () => {
    expect(contactValuesOf({ contacts: [] })).toEqual(values({ phones: [""] }));
    const unmarked = [{ kind: "PHONE", value: "08012345678", isPrimary: false, isPublic: true }];
    expect(contactValuesOf({ contacts: unmarked }).phones).toEqual(["08012345678"]);
    expect(contactValuesOf({ contacts: unmarked }).primaryPhone).toBe(0);
  });

  it.each([
    ["9876543210", "+919876543210"],
    ["98765 43210", "+919876543210"],
    ["+91 98765-43210", "+919876543210"],
    ["919876543210", "+919876543210"],
    ["09876543210", "+919876543210"],
    ["8012345678", "+918012345678"],
    ["080 1234 5678", "+918012345678"],
    ["5876543210", null],
    ["0112345678", null],
    ["987654321", null],
    ["98765432100", null],
    ["+1 9876543210", null],
  ])("reads %s as %s", (typed, number) => {
    expect(phoneNumberOf(typed)).toBe(number);
  });

  it("S-59: unticks the email when its address changes, and keeps it for the same one", () => {
    const shown = values({ email: "a@b.in", isEmailPublic: true });
    expect(withEmail(shown, "a@b.in")).toEqual(shown);
    expect(withEmail(shown, "c@b.in")).toEqual({ ...shown, email: "c@b.in", isEmailPublic: false });
  });

  it("adds phones up to three", () => {
    const two = withPhoneAdded(values());
    expect(two.phones).toEqual(["9876543210", ""]);
    const three = withPhoneAdded(two);
    expect(withPhoneAdded(three)).toBe(three);
  });

  it.each([
    ["the primary one", 1, { primaryPhone: 1, whatsApp: 2 }, { primaryPhone: 0, whatsApp: 1 }],
    [
      "one before the primary",
      0,
      { primaryPhone: 2, whatsApp: 0 },
      { primaryPhone: 1, whatsApp: null },
    ],
    ["one after both", 2, { primaryPhone: 1, whatsApp: 0 }, { primaryPhone: 1, whatsApp: 0 }],
    [
      "one with no WhatsApp",
      2,
      { primaryPhone: 0, whatsApp: null },
      { primaryPhone: 0, whatsApp: null },
    ],
  ])("removes %s; the choices follow their phones", (_, index, before, after) => {
    const three = values({ phones: ["9876543210", "9876543211", "9876543212"], ...before });
    const removed = withoutPhone(three, index);
    expect(removed.phones).toHaveLength(2);
    expect(removed.phones).not.toContain(three.phones[index]);
    expect({ primaryPhone: removed.primaryPhone, whatsApp: removed.whatsApp }).toEqual(after);
  });

  it("is the same with the same values", () => {
    expect(isSameContacts(values(), values())).toBe(true);
    expect(isSameContacts(values(), values({ isEmailPublic: true }))).toBe(false);
  });
});

describe("the contacts' checks and set", () => {
  it("names each phone's problem under it", () => {
    const typed = values({ phones: ["", "12345", "98765 43210", "9876543210"] });
    expect(contactProblems(typed, "en")).toEqual({
      phone0: "Enter a phone number.",
      phone1: "Enter a 10-digit mobile number or a Bengaluru landline.",
      phone3: "This number is already listed.",
    });
  });

  it.each([
    ["meera@example.in", undefined],
    ["", undefined],
    ["meera@example", "Enter an email address like name@example.com."],
    ["me era@example.in", "Enter an email address like name@example.com."],
    [`${"a".repeat(244)}@example.in`, "Enter an email address like name@example.com."],
  ])("checks an email of %s", (email, problem) => {
    expect(contactProblems(values({ email }), "en").email).toBe(problem);
  });

  it("takes an email of 254 characters", () => {
    expect(contactProblems(values({ email: `${"a".repeat(243)}@example.in` }), "en")).toEqual({});
  });

  it("S-59: sends phones without isPublic, WhatsApp as one, and the email's isPublic", () => {
    const typed = values({
      phones: ["9876543210", "080 1234 5678"],
      primaryPhone: 1,
      whatsApp: 0,
      email: " meera@example.in ",
      isEmailPublic: false,
    });
    expect(contactsOf(typed)).toEqual([
      { kind: "PHONE", value: "+919876543210", isPrimary: false },
      { kind: "PHONE", value: "+918012345678", isPrimary: true },
      { kind: "WHATSAPP", value: "+919876543210", isPrimary: true },
      { kind: "EMAIL", value: "meera@example.in", isPrimary: true, isPublic: false },
    ]);
  });

  it("sends no WhatsApp and no email when there are none", () => {
    expect(contactsOf(values())).toEqual([
      { kind: "PHONE", value: "+919876543210", isPrimary: true },
    ]);
  });
});
