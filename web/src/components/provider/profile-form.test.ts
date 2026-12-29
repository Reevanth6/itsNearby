import { describe, expect, it } from "vitest";
import { aBusiness, aClaimDraft } from "./fixtures";
import {
  canEdit,
  changesOf,
  keptEdits,
  problemText,
  profileProblems,
  valuesOf,
  withdrawal,
  withDraft,
} from "./profile-form";

// ST-053 slice b (§17.3, §20 U6, §21.4; AC-b5–AC-b7): what the profile form edits and sends.

const pendingName = {
  displayName: "Meera",
  displayNameKn: null,
  requestedAt: "2026-12-01T00:00:00Z",
};

describe("withDraft", () => {
  const listing = valuesOf(aBusiness({ displayNameKn: "ಮೀರಾ", website: "https://meera.in" }));

  it("DEC-105: puts the claimant's words over the listing's", () => {
    const draft = aClaimDraft({ website: "https://boutique.in" });
    expect(withDraft(listing, draft)).toEqual({
      displayName: "Meera Boutique",
      displayNameKn: "ಮೀರಾ",
      description: "Blouses, alterations and pickup",
      website: "https://boutique.in",
    });
  });

  it("keeps the listing's where they wrote none, and all of it without a draft", () => {
    const nameAlone = aClaimDraft({ description: null, website: null });
    expect(withDraft(listing, nameAlone)).toEqual({ ...listing, displayName: "Meera Boutique" });
    expect(withDraft(listing, null)).toBe(listing);
  });
});

describe("valuesOf", () => {
  it("starts from the business, with empty text for what it lacks", () => {
    expect(valuesOf(aBusiness())).toEqual({
      displayName: "Meera Tailors",
      displayNameKn: "",
      description: "Blouses and alterations",
      website: "",
    });
    expect(valuesOf(aBusiness({ description: null, website: "https://meera.in" }))).toMatchObject({
      description: "",
      website: "https://meera.in",
    });
  });

  it("DEC-055: starts the names from a waiting rename", () => {
    const business = aBusiness({
      displayNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್",
      pendingName: { ...pendingName, displayNameKn: "ಮೀರಾ" },
    });
    expect(valuesOf(business)).toMatchObject({ displayName: "Meera", displayNameKn: "ಮೀರಾ" });
  });
});

describe("changesOf and keptEdits", () => {
  const start = valuesOf(aBusiness());

  it("sends only what changed, and an emptied field as empty text", () => {
    expect(changesOf(start, start)).toEqual({});
    expect(changesOf(start, { ...start, description: "", website: "https://meera.in" })).toEqual({
      description: "",
      website: "https://meera.in",
    });
  });

  it("keeps what was typed in a field that wasn't sent", () => {
    const typed = { ...start, displayName: "Meera", description: "Typed meanwhile" };
    const saved = { ...start, displayName: "Meera" };
    expect(keptEdits(typed, saved, { displayName: "Meera" })).toEqual({
      ...saved,
      description: "Typed meanwhile",
    });
  });
});

describe("withdrawal", () => {
  it("sends the public names back", () => {
    expect(withdrawal(aBusiness({ pendingName }))).toEqual({
      displayName: "Meera Tailors",
      displayNameKn: "",
    });
    expect(withdrawal(aBusiness({ displayNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್" }))).toEqual({
      displayName: "Meera Tailors",
      displayNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್",
    });
  });
});

describe("canEdit", () => {
  it.each([
    [aBusiness(), true],
    [aBusiness({ operationalStatus: "TEMPORARILY_CLOSED" }), true],
    [aBusiness({ permissions: ["branch.create"] }), false],
    [aBusiness({ operationalStatus: "SUSPENDED" }), false],
    [aBusiness({ operationalStatus: "PERMANENTLY_CLOSED" }), false],
  ])("AC-b9: decides from the permission and the state (%#)", (business, expected) => {
    expect(canEdit(business)).toBe(expected);
  });
});

describe("profileProblems", () => {
  const start = valuesOf(aBusiness());

  it.each([
    [{}, {}],
    [{ website: "HTTPS://meera.in" }, {}],
    [{ website: "http://meera.in" }, { website: "https_required" }],
    [{ displayName: " M " }, { displayName: "too_short" }],
    [{ displayNameKn: "ಮ".repeat(120), description: "x".repeat(2000) }, {}],
    [{ displayNameKn: "ಮ".repeat(121) }, { displayNameKn: "too_long" }],
    [{ description: "x".repeat(2001) }, { description: "too_long" }],
  ])("BUG-050: tells by itself what is wrong with %j", (typed, problems) => {
    expect(profileProblems({ ...start, ...typed })).toEqual(problems);
  });
});

describe("problemText", () => {
  it.each([
    [{ field: "description", code: "contact_details_not_allowed" }, "Remove phone numbers"],
    [{ field: "description", code: "too_long" }, "Use at most 2000 characters."],
    [{ field: "displayName", code: "too_long" }, "Use at most 120 characters."],
    [{ field: "website", code: "too_long" }, "Check this field."],
    [{ field: "categoryIds", code: "too_long" }, "Check this field."],
    [{ field: "displayName", code: "too_short" }, "Use at least 2 characters."],
    [{ field: "website", code: "https_required" }, "starts with https://"],
    [{ field: "displayName", code: "invalid" }, "This has hidden characters"],
    [{ field: "description", code: "invalid" }, "This has hidden characters"],
    [{ field: "categoryIds", code: "invalid" }, "Check this field."],
    [{ field: "displayName", code: "of a newer API" }, "Check this field."],
  ])("AC-b7: says %j in the form's words", (problem, says) => {
    expect(problemText(problem, "en")).toContain(says);
  });

  it("speaks Kannada on a Kannada page", () => {
    expect(problemText({ field: "displayName", code: "too_short" }, "kn")).toBe(
      "ಕನಿಷ್ಠ 2 ಅಕ್ಷರಗಳನ್ನು ಬಳಸಿ.",
    );
  });
});
