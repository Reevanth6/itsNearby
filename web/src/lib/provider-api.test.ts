import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aBranch, aBusiness, aClaimDraft, aMyBusiness } from "@/components/provider/fixtures";
import { ApiError } from "@/lib/auth";
import { CONSENTS_FIRST } from "./missing-consents";
import {
  providerRefusalOf,
  readBusiness,
  readBusinessBranches,
  readMyBusinesses,
  saveLanguage,
  setOperationalStatus,
  updateBusiness,
} from "./provider-api";

// ST-053 slice b (§17.3, §21.4): the provider dashboard's client.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body: unknown,
        headers?: Record<string, string>,
      ) => Promise<Response>
    >(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  getWithSession: auth.getWithSession,
  sendWithSession: auth.sendWithSession,
}));

function json(body: unknown): Response {
  return new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" } });
}

let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("the reads", () => {
  it("reads the caller's businesses", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [aMyBusiness()] }));
    expect(await readMyBusinesses()).toEqual({ status: "found", value: [aMyBusiness()] });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/provider/businesses");
  });

  it("reads one business by its escaped id, with or without a pending name", async () => {
    const pending = aBusiness({
      pendingName: {
        displayName: "Meera",
        displayNameKn: null,
        requestedAt: "2026-12-01T00:00:00Z",
      },
    });
    auth.getWithSession
      .mockResolvedValueOnce(json(pending))
      .mockResolvedValueOnce(json(aBusiness()));
    expect(await readBusiness("a/b")).toEqual({ status: "found", value: pending });
    expect(auth.getWithSession).toHaveBeenLastCalledWith("/v1/provider/businesses/a%2Fb");
    expect(await readBusiness("b")).toEqual({ status: "found", value: aBusiness() });
  });

  it("reads a waiting website, and the link customers see until then (ST-121)", async () => {
    for (const approved of [null, "https://old.example.in"]) {
      const business = aBusiness({
        website: "https://new.example.in",
        websiteReview: { approved },
      });
      auth.getWithSession.mockResolvedValueOnce(json(business));
      expect(await readBusiness("b")).toEqual({ status: "found", value: business });
    }
  });

  it("reads what the owner wrote while their claim was checked (DEC-105)", async () => {
    const business = aBusiness({ claimDraft: aClaimDraft() });
    auth.getWithSession.mockResolvedValueOnce(json(business));
    expect(await readBusiness("b")).toEqual({ status: "found", value: business });
  });

  it("reads the branches in the page's language", async () => {
    const branches = [
      aBranch(),
      aBranch({
        id: "branch-2",
        nameKn: "ಜಯನಗರ",
        locationReview: { reason: "MOVED_FAR" },
        liveStatus: { status: "OPEN", expiresAt: "2026-12-01T00:00:00Z", isCurrent: false },
        isLocationApproximate: true,
      }),
    ];
    auth.getWithSession.mockResolvedValue(json({ items: branches }));
    expect(await readBusinessBranches("b 1", "kn")).toEqual({ status: "found", value: branches });
    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/provider/businesses/b%201/branches?lang=kn",
    );
  });

  it.each([
    ["no list", {}],
    ["an item without a name", { items: [{ ...aMyBusiness(), name: 1 }] }],
    ["roles that are not texts", { items: [{ ...aMyBusiness(), roles: [1] }] }],
    ["no branch count", { items: [{ ...aMyBusiness(), branchCount: "2" }] }],
    ["a missing status", { items: [{ ...aMyBusiness(), operationalStatus: null }] }],
    ["a null item", { items: [null] }],
    ["a numeric Kannada name", { items: [{ ...aMyBusiness(), nameKn: 1 }] }],
  ])("warns of and refuses a business list with %s", async (_, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readMyBusinesses()).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Provider answer could not be read");
  });

  it.each([
    ["a null", null],
    ["a numeric description", { ...aBusiness(), description: 3 }],
    ["a numeric reopening date", { ...aBusiness(), reopensOn: 3 }],
    ["no permissions", { ...aBusiness(), permissions: undefined }],
    ["a texts branch count", { ...aBusiness(), branchCount: "2" }],
    ["no version", { ...aBusiness(), version: undefined }],
    ["no published count", { ...aBusiness(), publishedBranchCount: undefined }],
    ["a missing status", { ...aBusiness(), managementStatus: undefined }],
    ["a pending name of null", { ...aBusiness(), pendingName: null }],
    ["a waiting website of null", { ...aBusiness(), websiteReview: null }],
    ["a waiting website without the approved one", { ...aBusiness(), websiteReview: {} }],
    ["a numeric approved website", { ...aBusiness(), websiteReview: { approved: 1 } }],
    ["a claim's draft of null", { ...aBusiness(), claimDraft: null }],
    [
      "a claim's draft without its claim",
      { ...aBusiness(), claimDraft: { ...aClaimDraft(), claimId: undefined } },
    ],
    [
      "a numeric description in a claim's draft",
      { ...aBusiness(), claimDraft: { ...aClaimDraft(), description: 1 } },
    ],
    [
      "a numeric website in a claim's draft",
      { ...aBusiness(), claimDraft: { ...aClaimDraft(), website: 1 } },
    ],
    [
      "a pending name without a date",
      { ...aBusiness(), pendingName: { displayName: "M", displayNameKn: null } },
    ],
    [
      "a pending name with a numeric Kannada name",
      { ...aBusiness(), pendingName: { displayName: "M", displayNameKn: 1, requestedAt: "t" } },
    ],
  ])("warns of and refuses a business with %s", async (_, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readBusiness("b")).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalled();
  });

  it.each([
    ["no list", { items: null }],
    ["a null item", { items: [null] }],
    ["no id", { items: [{ ...aBranch(), id: undefined }] }],
    ["a numeric Kannada name", { items: [{ ...aBranch(), nameKn: 1 }] }],
    ["no location type", { items: [{ ...aBranch(), locationType: undefined }] }],
    ["a numeric locality", { items: [{ ...aBranch(), localityName: 1 }] }],
    ["a version that isn't a number", { items: [{ ...aBranch(), version: "3" }] }],
    ["blockers that are not texts", { items: [{ ...aBranch(), publishBlockers: [1] }] }],
    ["hours that are not a yes or no", { items: [{ ...aBranch(), hasHours: "yes" }] }],
    ["a review of another shape", { items: [{ ...aBranch(), locationReview: "MOVED" }] }],
    ["a review without a reason", { items: [{ ...aBranch(), locationReview: {} }] }],
    ["a live status of another shape", { items: [{ ...aBranch(), liveStatus: "OPEN" }] }],
    ["an approximate place of null", { items: [{ ...aBranch(), isLocationApproximate: null }] }],
    [
      "a live status without its flag",
      { items: [{ ...aBranch(), liveStatus: { status: "OPEN", expiresAt: "t" } }] },
    ],
    [
      "a live status without its time",
      { items: [{ ...aBranch(), liveStatus: { status: "OPEN", isCurrent: true } }] },
    ],
  ])("warns of and refuses branches with %s", async (_, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readBusinessBranches("b", "en")).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalled();
  });
});

describe("the writes", () => {
  it("saves changes at the version read", async () => {
    const saved = aBusiness({ description: "New", version: 5 });
    auth.sendWithSession.mockResolvedValue(json(saved));
    const outcome = await updateBusiness({ id: "b/1", version: 4 }, { description: "New" });
    expect(outcome).toEqual({ status: "found", value: saved });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/businesses/b%2F1",
      "PATCH",
      { description: "New" },
      { "If-Match": '"4"' },
    );
  });

  it("sets the operational status at the version read", async () => {
    const change = { status: "TEMPORARILY_CLOSED", reasonCode: "HOLIDAY", reopensOn: "2027-01-02" };
    const saved = {
      operationalStatus: "TEMPORARILY_CLOSED",
      reasonCode: "HOLIDAY",
      reopensOn: "2027-01-02",
      version: 5,
    };
    auth.sendWithSession.mockResolvedValue(json(saved));
    expect(await setOperationalStatus({ id: "b", version: 4 }, change)).toEqual({
      status: "found",
      value: saved,
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/businesses/b/operational-status",
      "POST",
      change,
      { "If-Match": '"4"' },
    );
  });

  it.each([
    ["no version", { operationalStatus: "ACTIVE", reasonCode: "REOPENED", reopensOn: null }],
    [
      "a numeric reopening date",
      { operationalStatus: "ACTIVE", reasonCode: "R", reopensOn: 1, version: 1 },
    ],
    ["no reason", { operationalStatus: "ACTIVE", reopensOn: null, version: 1 }],
    ["a null", null],
  ])("warns of and refuses a saved status with %s", async (_, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    const change = { status: "ACTIVE", reasonCode: "REOPENED", reopensOn: null };
    expect(await setOperationalStatus({ id: "b", version: 1 }, change)).toEqual({
      status: "unavailable",
    });
    expect(warn).toHaveBeenCalled();
  });

  it("says whether the language was saved", async () => {
    auth.sendWithSession
      .mockResolvedValueOnce(json({}))
      .mockRejectedValueOnce(new TypeError("offline"));
    expect(await saveLanguage("kn")).toBe(true);
    expect(auth.sendWithSession).toHaveBeenCalledWith("/v1/me", "PATCH", { preferredLocale: "kn" });
    expect(await saveLanguage("en")).toBe(false);
  });

  it("turns a refusal of a write into its outcome", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(412, "version_conflict", null));
    expect(await updateBusiness({ id: "b", version: 1 }, {})).toEqual({ status: "conflict" });
  });
});

describe("what a refusal means", () => {
  const fields = [{ field: "website", code: "https_required" }];

  it.each([
    [new ApiError(400, "validation_failed", null, fields), { status: "invalid", fields }],
    [new ApiError(401, "unauthenticated", null), { status: "signed-out" }],
    [new ApiError(403, "forbidden", null), { status: "not-found" }],
    [new ApiError(403, "consent_required", null), CONSENTS_FIRST], // BUG-038
    [new ApiError(404, "not_found", null), { status: "not-found" }],
    [new ApiError(412, "version_conflict", null), { status: "conflict" }],
    [new ApiError(422, "invalid_state_transition", null), { status: "not-allowed" }],
    [new ApiError(422, "validation_failed", null, fields), { status: "invalid", fields }],
    [new ApiError(429, "rate_limited", 30), { status: "rate-limited", retryAfterSeconds: 30 }],
    [new ApiError(500, "internal", null), { status: "unavailable" }],
    [new TypeError("offline"), { status: "unavailable" }],
  ])("reads %s", (error, expected) => {
    expect(providerRefusalOf(error)).toEqual(expected);
  });
});
