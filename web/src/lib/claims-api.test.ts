import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aClaim, aClaimSummary, anEvidence } from "@/components/provider/claim-fixtures";
import { ApiError } from "@/lib/auth";
import {
  appealClaim,
  attachEvidence,
  checkDuplicates,
  claimsRefusalOf,
  createBusiness,
  createClaim,
  listClaims,
  readClaim,
  removeEvidence,
  respondToClaim,
  submitClaim,
  withdrawClaim,
} from "./claims-api";
import { CONSENTS_FIRST } from "./missing-consents";

// ST-053 slice f (design §27.1, §28.1 A7, §30 item 3): onboarding's and the claim page's client.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body?: unknown,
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

const candidate = { businessId: "b-1", name: "Lakshmi Stores", claimable: true };
// What API-40.2 sends: a score and a locality the page never shows (U32).
const sentCandidate = { ...candidate, localityName: "Jayanagar", matchScore: "HIGH" };

// Every write names its person (security S-48).
const guard = { signal: new AbortController().signal, userId: "u-1" };

let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("onboarding's calls", () => {
  it("checks a name alone, keeping only what the page shows of each candidate", async () => {
    auth.sendWithSession.mockResolvedValue(json({ candidates: [sentCandidate] }));
    expect(await checkDuplicates("Lakshmi", null, guard)).toEqual({
      status: "found",
      value: [candidate],
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/businesses/duplicate-check",
      "POST",
      { name: "Lakshmi" },
      undefined,
      guard,
    );
  });

  it("checks a name with a phone", async () => {
    auth.sendWithSession.mockResolvedValue(json({ candidates: [] }));
    await checkDuplicates("Lakshmi", "9876543210", guard);
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      expect.any(String),
      "POST",
      { name: "Lakshmi", phone: "9876543210" },
      undefined,
      guard,
    );
  });

  it("creates a business with its key and whether candidates were seen", async () => {
    auth.sendWithSession.mockResolvedValue(json({ id: "b-2", displayName: "Meera", version: 1 }));
    const business = {
      displayName: "Meera",
      displayNameKn: null,
      primaryCategoryId: "c-1",
      categoryIds: [],
      description: null,
    };
    expect(await createBusiness(business, true, "key-1", guard)).toEqual({
      status: "found",
      value: { id: "b-2", displayName: "Meera", version: 1 },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/businesses",
      "POST",
      { ...business, acknowledgeDuplicates: true },
      { "Idempotency-Key": "key-1" },
      guard,
    );
  });

  it("gives a create's 409 candidates, without their score or area", async () => {
    auth.sendWithSession.mockRejectedValue(
      new ApiError(409, "duplicate_business_suspected", null, [], [sentCandidate]),
    );
    expect(
      await createBusiness(
        {
          displayName: "Meera",
          displayNameKn: null,
          primaryCategoryId: "c",
          categoryIds: [],
          description: null,
        },
        false,
        "k",
        guard,
      ),
    ).toEqual({ status: "duplicates", candidates: [candidate] });
  });

  it("creates a claim with its key; the server decides the type", async () => {
    auth.sendWithSession.mockResolvedValue(json(aClaim()));
    const claim = { businessId: "b-1", relationship: "OWNER", note: null };
    expect(await createClaim(claim, "key-2", guard)).toEqual({ status: "found", value: aClaim() });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/claims",
      "POST",
      claim,
      { "Idempotency-Key": "key-2" },
      guard,
    );
  });
});

describe("the claim's reads", () => {
  it("lists the first 50 claims", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [aClaimSummary()], nextCursor: null }));
    expect(await listClaims()).toEqual({ status: "found", value: [aClaimSummary()] });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/provider/claims?limit=50");
  });

  it("§33.1, BUG-045: keeps a summary's flags, the previous API's none as false", async () => {
    const previous = aClaimSummary();
    Reflect.deleteProperty(previous, "appealable");
    Reflect.deleteProperty(previous, "hasMessage");
    const appealable = aClaimSummary({ id: "c-2", status: "REJECTED", appealable: true });
    const answered = aClaimSummary({ id: "c-3", status: "APPROVED", hasMessage: true });
    auth.getWithSession.mockResolvedValue(
      json({ items: [previous, appealable, answered], nextCursor: null }),
    );
    expect(await listClaims()).toEqual({
      status: "found",
      value: [{ ...previous, appealable: false, hasMessage: false }, appealable, answered],
    });
  });

  it("reads one claim by its escaped id, in every optional shape", async () => {
    const decided = aClaim({
      status: "REJECTED",
      decisionReasonCode: "MISMATCH",
      decisionNote: "Name differs",
      appealable: true,
      appealBy: "2027-01-18T00:00:00Z",
      evidence: [anEvidence(), anEvidence({ deletedReason: "SHOWS_AADHAAR" })],
    });
    auth.getWithSession.mockResolvedValueOnce(json(decided)).mockResolvedValueOnce(json(aClaim()));
    expect(await readClaim("a/b")).toEqual({ status: "found", value: decided });
    expect(auth.getWithSession).toHaveBeenLastCalledWith("/v1/provider/claims/a%2Fb");
    expect(await readClaim("c")).toEqual({ status: "found", value: aClaim() });
  });

  it("DEC-099: keeps a draft's last day, and reads a claim of the API before it", async () => {
    const draft = aClaim({ submitBy: "2027-03-18T05:00:00Z" });
    const previous = aClaim();
    Reflect.deleteProperty(previous, "submitBy");
    auth.getWithSession.mockResolvedValueOnce(json(draft)).mockResolvedValueOnce(json(previous));
    expect(await readClaim("c")).toEqual({ status: "found", value: draft });
    expect(await readClaim("c")).toEqual({ status: "found", value: previous });
  });

  it.each([
    ["a list without items", () => listClaims(), { nextCursor: null }],
    [
      "a summary without a target",
      () => listClaims(),
      { items: [{ ...aClaimSummary(), target: 1 }] },
    ],
    ["a claim without a relationship", () => readClaim("c"), { ...aClaim(), relationship: null }],
    ["a claim with an unreadable note", () => readClaim("c"), { ...aClaim(), decisionNote: 3 }],
    ["a claim without appealable", () => readClaim("c"), { ...aClaim(), appealable: "no" }],
    ["a claim with an unreadable last day", () => readClaim("c"), { ...aClaim(), submitBy: 90 }],
    [
      "a summary's appealable of another shape",
      () => listClaims(),
      { items: [{ ...aClaimSummary(), appealable: "no" }] },
    ],
    [
      "a summary's message flag of another shape",
      () => listClaims(),
      { items: [{ ...aClaimSummary(), hasMessage: "no" }] },
    ],
    ["evidence of another shape", () => readClaim("c"), { ...aClaim(), evidence: [{ id: "e" }] }],
    [
      "a deleted file whose reason is no text",
      () => readClaim("c"),
      { ...aClaim(), evidence: [{ ...anEvidence(), deletedReason: 1 }] },
    ],
    [
      "a requirement of another shape",
      () => readClaim("c"),
      { ...aClaim(), requiredEvidence: [1] },
    ],
    ["history of another shape", () => readClaim("c"), { ...aClaim(), history: [{ at: 1 }] }],
    ["a list that isn't one", () => listClaims(), null],
  ])("warns and is unavailable for %s", async (_, call, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await call()).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Provider answer could not be read");
  });

  it.each([
    [
      "candidates of another shape",
      () => checkDuplicates("ab", null, guard),
      { candidates: [{ name: 1 }] },
    ],
    [
      "a candidate without claimable",
      () => checkDuplicates("ab", null, guard),
      { candidates: [{ businessId: "b", name: "n" }] },
    ],
    [
      "a created business without an id",
      () => createBusiness({} as never, false, "k", guard),
      { displayName: "x" },
    ],
    [
      "attached evidence without hasReference",
      () =>
        attachEvidence(
          "c",
          { evidenceType: "UTILITY_BILL", mediaAssetId: "m", reference: null },
          guard,
        ),
      { ...anEvidence(), hasReference: undefined },
    ],
  ])("warns and is unavailable for %s", async (_, call, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    expect(await call()).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Provider answer could not be read");
  });
});

describe("the claim's actions", () => {
  beforeEach(() => auth.sendWithSession.mockResolvedValue(json(aClaim())));

  it.each([
    [
      "withdraws",
      () => withdrawClaim("a/b", "k1", guard),
      "/withdraw",
      undefined,
      { "Idempotency-Key": "k1" },
    ],
    [
      "submits",
      () => submitClaim("a/b", "k2", guard),
      "/submit",
      undefined,
      { "Idempotency-Key": "k2" },
    ],
    [
      "appeals",
      () => appealClaim("a/b", { reason: "Here is why", evidenceIds: ["e-1", "e-3"] }, "k3", guard),
      "/appeals",
      { reason: "Here is why", evidenceIds: ["e-1", "e-3"] },
      { "Idempotency-Key": "k3" },
    ],
    [
      "replies, with no key",
      () => respondToClaim("a/b", "Sent the bill", ["e-2"], guard),
      "/respond",
      { note: "Sent the bill", evidenceIds: ["e-2"] },
      undefined,
    ],
  ])("%s", async (_, call, suffix, body, headers) => {
    expect(await call()).toEqual({ status: "found", value: aClaim() });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `/v1/provider/claims/a%2Fb${suffix}`,
      "POST",
      body,
      headers,
      guard,
    );
  });

  it("attaches a file without a reference, or a GST certificate with its GSTIN", async () => {
    auth.sendWithSession.mockResolvedValue(json(anEvidence()));
    const bill = { evidenceType: "UTILITY_BILL", mediaAssetId: "m-1", reference: null };
    expect(await attachEvidence("c/1", bill, guard)).toEqual({
      status: "found",
      value: anEvidence(),
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/claims/c%2F1/evidence",
      "POST",
      { evidenceType: "UTILITY_BILL", mediaAssetId: "m-1" },
      undefined,
      guard,
    );
    const gst = {
      evidenceType: "GST_CERTIFICATE",
      mediaAssetId: "m-2",
      reference: "29ABCDE1234F1Z5",
    };
    await attachEvidence("c", gst, guard);
    expect(auth.sendWithSession).toHaveBeenLastCalledWith(
      "/v1/provider/claims/c/evidence",
      "POST",
      gst,
      undefined,
      guard,
    );
  });

  it("S-49: counts a 404 as removed (a repeat after a lost answer), but not a 403", async () => {
    auth.sendWithSession.mockRejectedValueOnce(new ApiError(404, "not_found", null));
    expect(await removeEvidence("c", "e", guard)).toEqual({ status: "found", value: true });
    auth.sendWithSession.mockRejectedValueOnce(new ApiError(403, "forbidden", null));
    expect(await removeEvidence("c", "e", guard)).toEqual({ status: "not-found" });
    auth.sendWithSession.mockRejectedValueOnce(new ApiError(409, "conflict", null));
    expect(await removeEvidence("c", "e", guard)).toEqual({ status: "refused", code: "conflict" });
  });

  it("removes an evidence item by its escaped ids", async () => {
    auth.sendWithSession.mockResolvedValue(new Response(null, { status: 204 }));
    expect(await removeEvidence("c/1", "e/1", guard)).toEqual({ status: "found", value: true });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/claims/c%2F1/evidence/e%2F1",
      "DELETE",
      undefined,
      undefined,
      guard,
    );
  });
});

describe("claimsRefusalOf", () => {
  const fields = [{ field: "note", code: "too_long" }];

  it.each([
    [new ApiError(400, "validation_failed", null, fields), { status: "invalid", fields }],
    [new ApiError(401, "unauthenticated", null), { status: "signed-out" }],
    [new ApiError(403, "forbidden", null), { status: "not-found" }],
    [new ApiError(403, "consent_required", null), CONSENTS_FIRST], // BUG-038
    [new ApiError(404, "not_found", null), { status: "not-found" }],
    [
      new ApiError(409, "claim_already_open", null),
      { status: "refused", code: "claim_already_open" },
    ],
    [new ApiError(409, "conflict", null), { status: "refused", code: "conflict" }],
    [new ApiError(412, "version_conflict", null), { status: "refused", code: "version_conflict" }],
    [
      new ApiError(428, "precondition_required", null),
      { status: "refused", code: "precondition_required" },
    ],
    [new ApiError(413, "payload_too_large", null), { status: "too-large" }],
    [new ApiError(415, "unsupported_media_type", null), { status: "wrong-type" }],
    [new ApiError(422, "contact_details_not_allowed", null, fields), { status: "invalid", fields }],
    [
      new ApiError(422, "evidence_required", null),
      { status: "refused", code: "evidence_required" },
    ],
    [new ApiError(429, "rate_limited", 120), { status: "rate-limited", retryAfterSeconds: 120 }],
    [new ApiError(0, "network", null), { status: "offline" }],
    [new ApiError(500, "unknown", null), { status: "unavailable" }],
    [new Error("boom"), { status: "unavailable" }],
  ])("reads %o", (error, expected) => {
    expect(claimsRefusalOf(error)).toEqual(expected);
  });

  it("warns and is unavailable for a 409 whose candidates can't be read", () => {
    const error = new ApiError(409, "duplicate_business_suspected", null, [], [{ name: 2 }]);
    expect(claimsRefusalOf(error)).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Provider answer could not be read");
  });
});
