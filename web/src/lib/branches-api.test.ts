import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aProviderBranch } from "@/components/provider/branch/branch-fixtures";
import { ApiError, type CallGuard } from "@/lib/auth";
import {
  branchRefusalOf,
  createBranch,
  lookUpAddress,
  readBranch,
  updateBranch,
  type NewBranch,
} from "./branches-api";
import { CONSENTS_FIRST } from "./missing-consents";

// ST-053 slice c1 (design §33.2, §33.10): the branch pages' client.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string, guard?: unknown) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body: unknown,
        headers?: Record<string, string>,
        guard?: unknown,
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

const guard: CallGuard = { signal: new AbortController().signal, userId: "user-1" };
let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

const newBranch: NewBranch = {
  businessId: "business-1",
  name: "Jayanagar",
  nameKn: null,
  locationType: "STOREFRONT",
  publicLocation: { source: "GEOCODED_ADDRESS", addressText: "12, 4th Block" },
  localityId: "loc-1",
  pincode: "560011",
};

const radius = {
  kind: "RADIUS",
  radiusKm: 5,
  localityIds: null,
  aroundLocalityId: "loc-1",
  aroundLocality: { id: "loc-1", name: "Jayanagar", nameKn: null },
};
const listed = {
  kind: "LOCALITIES",
  radiusKm: null,
  localityIds: ["loc-2"],
  aroundLocalityId: null,
  localities: [{ id: "loc-2", name: "Koramangala", nameKn: "ಕೋರಮಂಗಲ" }],
};
const phone = { kind: "PHONE", value: "+919876543210", isPrimary: true, isPublic: true };

describe("the branch's read and writes", () => {
  it("ST-053 c2: reads a branch's areas, named or not, and its contacts", async () => {
    const drawn = { kind: "POLYGON", radiusKm: null, localityIds: null, aroundLocalityId: null };
    const unnamed = { ...listed, localities: null, aroundLocality: null };
    const email = { kind: "EMAIL", value: "a@b.in", isPrimary: true, isPublic: false };
    const branch = aProviderBranch({
      serviceAreas: [radius, unnamed, drawn],
      contacts: [phone, email],
    });
    auth.getWithSession.mockResolvedValue(json(branch));
    expect(await readBranch("b", guard)).toEqual({ status: "found", value: branch });
  });

  it("S-56: reads a branch by its escaped id with the page's guard", async () => {
    auth.getWithSession.mockResolvedValue(json(aProviderBranch()));
    expect(await readBranch("a/b", guard)).toEqual({ status: "found", value: aProviderBranch() });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/provider/branches/a%2Fb", guard);
  });

  it("§33.10 item 1: reads the previous API's branch without a locality name", async () => {
    const previous = aProviderBranch();
    Reflect.deleteProperty(previous, "locality");
    auth.getWithSession.mockResolvedValue(json(previous));
    expect(await readBranch("b", guard)).toEqual({ status: "found", value: previous });
  });

  it("reads a service-area branch with its private address and a waiting location", async () => {
    const branch = aProviderBranch({
      locationType: "SERVICE_AREA_ONLY",
      publicLocation: null,
      pincode: null,
      locationAccuracyM: null,
      locality: null,
      locationReview: { reason: "MOVED_FAR", pending: null },
      privateAddress: { line1: "2nd Cross", line2: null, landmark: null, pincode: "560034" },
    });
    auth.getWithSession.mockResolvedValue(json(branch));
    expect(await readBranch("b", guard)).toEqual({ status: "found", value: branch });
  });

  it("creates a branch with its attempt's key and the guard", async () => {
    auth.sendWithSession.mockResolvedValue(json(aProviderBranch()));
    expect(await createBranch(newBranch, "key-1", guard)).toEqual({
      status: "found",
      value: aProviderBranch(),
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/branches",
      "POST",
      newBranch,
      { "Idempotency-Key": "key-1" },
      guard,
    );
  });

  it("changes a branch at the version read", async () => {
    auth.sendWithSession.mockResolvedValue(json(aProviderBranch({ version: 5 })));
    const outcome = await updateBranch({ id: "b/1", version: 4 }, { name: "New" }, guard);
    expect(outcome).toEqual({ status: "found", value: aProviderBranch({ version: 5 }) });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/branches/b%2F1",
      "PATCH",
      { name: "New" },
      { "If-Match": '"4"' },
      guard,
    );
  });

  it("§33.1: looks up an address with the checks left, none from the previous API", async () => {
    const question = { line1: "12", landmark: null, localityId: "loc-1", pincode: "560011" };
    const answer = { point: { lat: 12.9, lon: 77.5 }, confidence: 0.8, source: "FAKE" };
    auth.sendWithSession
      .mockResolvedValueOnce(json({ ...answer, lookupsLeft: 7 }))
      .mockResolvedValueOnce(json(answer));
    expect(await lookUpAddress(question, guard)).toEqual({
      status: "found",
      value: { point: answer.point, confidence: 0.8, lookupsLeft: 7 },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/geo/geocode-address",
      "POST",
      question,
      undefined,
      guard,
    );
    expect(await lookUpAddress(question, guard)).toEqual({
      status: "found",
      value: { point: answer.point, confidence: 0.8, lookupsLeft: null },
    });
  });

  it.each([
    ["not an object", null],
    ["no id", { ...aProviderBranch(), id: 1 }],
    ["a numeric Kannada name", { ...aProviderBranch(), nameKn: 1 }],
    ["an accuracy that isn't a number", { ...aProviderBranch(), locationAccuracyM: "5" }],
    ["no approximate flag", { ...aProviderBranch(), isLocationApproximate: "no" }],
    ["no version", { ...aProviderBranch(), version: undefined }],
    ["a location without a point", { ...aProviderBranch(), publicLocation: { addressText: "x" } }],
    [
      "a location with a numeric address",
      { ...aProviderBranch(), publicLocation: { lat: 1, lon: 2, addressText: 3 } },
    ],
    ["a locality without a name", { ...aProviderBranch(), locality: { id: "l" } }],
    ["a review of another shape", { ...aProviderBranch(), locationReview: "MOVED" }],
    ["a review without a reason", { ...aProviderBranch(), locationReview: { pending: null } }],
    [
      "a pending address that isn't text",
      { ...aProviderBranch(), locationReview: { reason: "R", pending: { addressText: 1 } } },
    ],
    [
      "a review's pending of another shape",
      { ...aProviderBranch(), locationReview: { reason: "MOVED_FAR", pending: 1 } },
    ],
    [
      "a private address without line 1",
      { ...aProviderBranch(), privateAddress: { pincode: "5" } },
    ],
    ["no service areas (c2)", { ...aProviderBranch(), serviceAreas: undefined }],
    ["no contacts (c2)", { ...aProviderBranch(), contacts: null }],
    ["an area that isn't one", { ...aProviderBranch(), serviceAreas: [1] }],
    ["an area without a kind", { ...aProviderBranch(), serviceAreas: [{ ...radius, kind: 1 }] }],
    ["a radius of text", { ...aProviderBranch(), serviceAreas: [{ ...radius, radiusKm: "5" }] }],
    [
      "locality ids of numbers",
      { ...aProviderBranch(), serviceAreas: [{ ...listed, localityIds: [1] }] },
    ],
    [
      "a centre id of a number",
      { ...aProviderBranch(), serviceAreas: [{ ...radius, aroundLocalityId: 1 }] },
    ],
    [
      "named localities unnamed",
      { ...aProviderBranch(), serviceAreas: [{ ...listed, localities: [{ id: "l" }] }] },
    ],
    [
      "a centre unnamed",
      { ...aProviderBranch(), serviceAreas: [{ ...radius, aroundLocality: { id: "l" } }] },
    ],
    ["a contact that isn't one", { ...aProviderBranch(), contacts: ["+919876543210"] }],
    ["a contact without a kind", { ...aProviderBranch(), contacts: [{ ...phone, kind: null }] }],
    ["a contact without a value", { ...aProviderBranch(), contacts: [{ ...phone, value: 9 }] }],
    [
      "a contact with no primary flag",
      { ...aProviderBranch(), contacts: [{ ...phone, isPrimary: "y" }] },
    ],
    [
      "a contact with no public flag",
      { ...aProviderBranch(), contacts: [{ ...phone, isPublic: undefined }] },
    ],
  ])("warns of and refuses a branch that is %s", async (_, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readBranch("b", guard)).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Branch answer could not be read");
  });

  it.each([
    ["no point", { confidence: 1 }],
    ["a point that isn't one", { point: { lat: "1", lon: 2 }, confidence: 1 }],
    ["no confidence", { point: { lat: 1, lon: 2 } }],
  ])("warns of and refuses a look-up's answer with %s", async (_, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    const question = { line1: "12", landmark: null, localityId: "l", pincode: "560011" };
    expect(await lookUpAddress(question, guard)).toEqual({ status: "unavailable" });
  });
});

describe("what a refusal means", () => {
  const problem = (status: number, code: string, fields: { field: string; code: string }[] = []) =>
    new ApiError(status, code, null, fields);

  it.each([
    [problem(0, "network"), { status: "offline" }],
    [problem(400, "validation_failed"), { status: "invalid", fields: [] }],
    [problem(401, "unauthenticated"), { status: "signed-out" }],
    [problem(403, "forbidden"), { status: "not-found" }],
    [problem(403, "consent_required"), CONSENTS_FIRST], // BUG-038
    [problem(404, "not_found"), { status: "not-found" }],
    [problem(409, "conflict"), { status: "refused", code: "conflict" }],
    [problem(412, "version_conflict"), { status: "conflict" }],
    [
      problem(422, "location_accuracy_too_low"),
      { status: "refused", code: "location_accuracy_too_low" },
    ],
    [
      problem(422, "validation_failed", [{ field: "name", code: "contact_details_not_allowed" }]),
      { status: "invalid", fields: [{ field: "name", code: "contact_details_not_allowed" }] },
    ],
    [problem(503, "dependency_unavailable"), { status: "lookup-down" }],
    [problem(503, "unavailable"), { status: "unavailable" }],
    [problem(500, "internal"), { status: "unavailable" }],
    [new Error("boom"), { status: "unavailable" }],
  ])("reads %s", (error, refusal) => {
    expect(branchRefusalOf(error)).toEqual(refusal);
  });

  it("keeps a 429's wait", () => {
    const limited = new ApiError(429, "rate_limited", 60);
    expect(branchRefusalOf(limited)).toEqual({ status: "rate-limited", retryAfterSeconds: 60 });
  });
});
