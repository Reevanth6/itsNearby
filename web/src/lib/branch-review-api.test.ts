import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aContact, aLocation } from "@/components/admin/branches/fixtures";
import { ApiError } from "@/lib/auth";
import {
  branchRefusalOf,
  decide,
  findContact,
  findLocation,
  listContacts,
  listLocations,
} from "./branch-review-api";
import { FACTOR_REQUIRED } from "./staff-factor";

// ST-051 slice 5 (§26.3, §26.4, §31): the console's client for the staff checks of flagged
// branches.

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

describe("the lists", () => {
  it("reads the first page of locations without a cursor, and a later one with it", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [aLocation()], nextCursor: "c 1" }));
    expect(await listLocations(null)).toEqual({
      status: "done",
      value: { items: [aLocation()], nextCursor: "c 1" },
    });
    expect(auth.getWithSession).toHaveBeenLastCalledWith("/v1/admin/branch-locations");

    await listLocations("c 1&x=1");
    expect(auth.getWithSession).toHaveBeenLastCalledWith(
      "/v1/admin/branch-locations?cursor=c+1%26x%3D1",
    );
  });

  it("reads the phone changes", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [aContact()], nextCursor: null }));
    expect(await listContacts(null)).toEqual({
      status: "done",
      value: { items: [aContact()], nextCursor: null },
    });
    expect(auth.getWithSession).toHaveBeenLastCalledWith("/v1/admin/branch-contacts");
  });

  it("takes a draft's location with no current point and nothing measured", async () => {
    const draft = aLocation({
      status: "DRAFT",
      current: null,
      distanceMetres: null,
      proposed: { ...aLocation().proposed!, accuracyM: null, addressText: null },
    });
    auth.getWithSession.mockResolvedValue(json({ items: [draft], nextCursor: null }));
    expect(await listLocations(null)).toEqual({
      status: "done",
      value: { items: [draft], nextCursor: null },
    });
  });

  // CS-17: an answer of another shape is a fault, warned of and shown as unavailable.
  it.each([
    ["no items", { nextCursor: null }],
    ["a cursor that isn't text", { items: [], nextCursor: 3 }],
    ["no version", { items: [aLocation({ version: "7" as unknown as number })], nextCursor: null }],
    [
      "a point without numbers",
      { items: [aLocation({ proposed: null, current: { lat: "1" } as never })], nextCursor: null },
    ],
    [
      "a proposed point with a text accuracy",
      {
        items: [aLocation({ proposed: { ...aLocation().proposed!, accuracyM: "3" as never } })],
        nextCursor: null,
      },
    ],
    [
      "a distance that isn't a number",
      { items: [aLocation({ distanceMetres: "5" as never })], nextCursor: null },
    ],
    [
      "a change without a role",
      { items: [aLocation({ recentChanges: [{ occurredAt: "x" } as never] })], nextCursor: null },
    ],
    [
      "a change whose moved is text",
      {
        items: [
          aLocation({
            recentChanges: [{ ...aLocation().recentChanges[0], movedMetres: "1" as never }],
          }),
        ],
        nextCursor: null,
      },
    ],
    [
      "no location type",
      { items: [aLocation({ locationType: undefined as never })], nextCursor: null },
    ],
    [
      "no 30-day count",
      { items: [aLocation({ changesIn30Days: null as never })], nextCursor: null },
    ],
    ["a body that is null", null],
  ])("refuses a location page with %s", async (_, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await listLocations(null)).toEqual({ status: "refused", refusal: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Branch review answer could not be read");
  });

  it.each([
    ["phones that aren't text", { items: [aContact({ phones: [1 as never] })], nextCursor: null }],
    [
      "previous phones missing",
      {
        items: [aContact({ recentChanges: [{ occurredAt: "x", actorRole: "NONE" } as never] })],
        nextCursor: null,
      },
    ],
    [
      "a change without a role",
      {
        items: [aContact({ recentChanges: [{ occurredAt: "x", previousPhones: [] } as never] })],
        nextCursor: null,
      },
    ],
    ["an item that isn't an object", { items: ["branch-2"], nextCursor: null }],
  ])("refuses a contact page with %s", async (_, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await listContacts(null)).toEqual({ status: "refused", refusal: "unavailable" });
  });
});

describe("reading one flagged branch", () => {
  it("reads the branch's own item, its id made safe for the path", async () => {
    auth.getWithSession.mockResolvedValueOnce(json(aLocation()));
    expect(await findLocation("branch/1")).toEqual({ status: "done", value: aLocation() });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/branch-locations/branch%2F1");
  });

  it("reads a phone change from the contacts list's item route", async () => {
    auth.getWithSession.mockResolvedValueOnce(json(aContact()));
    expect(await findContact("branch-2")).toEqual({ status: "done", value: aContact() });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/branch-contacts/branch-2");
  });

  it("accepts a point placed before its source was recorded", async () => {
    const location = aLocation();
    const older = { ...location, current: { ...location.current!, source: null } };
    auth.getWithSession.mockResolvedValueOnce(json(older));
    expect(await findLocation("branch-1")).toEqual({ status: "done", value: older });
  });

  it("answers not found when the branch isn't flagged now", async () => {
    auth.getWithSession.mockRejectedValueOnce(new ApiError(404, "not_found", null));
    expect(await findContact("branch-2")).toEqual({ status: "refused", refusal: "not-found" });
  });

  it("shows an answer of another shape as unavailable", async () => {
    auth.getWithSession.mockResolvedValueOnce(json({ branchId: "branch-1" }));
    expect(await findLocation("branch-1")).toEqual({ status: "refused", refusal: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Branch review answer could not be read");
  });
});

describe("the decision", () => {
  it("names the version read and the key of this opened version", async () => {
    auth.sendWithSession.mockResolvedValue(json({ branchId: "branch/1", version: 8 }));
    const outcome = await decide("locations", "branch/1", 7, "key-1", {
      decision: "REJECT",
      reasonCode: "OTHER",
      note: "  Not the shop's road  ",
    });
    expect(outcome).toEqual({ status: "done", value: { branchId: "branch/1", version: 8 } });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/branch-locations/branch%2F1/decision",
      "POST",
      { decision: "REJECT", reasonCode: "OTHER", note: "Not the shop's road" },
      { "Idempotency-Key": "key-1", "If-Match": '"7"' },
    );
  });

  it("sends an empty note as none, to the phone list's own path", async () => {
    auth.sendWithSession.mockResolvedValue(json({ branchId: "branch-2", version: 5 }));
    await decide("contacts", "branch-2", 4, "key-2", {
      decision: "CLEAR",
      reasonCode: "PHONES_CONFIRMED",
      note: "   ",
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/branch-contacts/branch-2/decision",
      "POST",
      { decision: "CLEAR", reasonCode: "PHONES_CONFIRMED", note: null },
      { "Idempotency-Key": "key-2", "If-Match": '"4"' },
    );
  });

  it.each([
    ["no version", { branchId: "branch-2" }],
    ["no branch id", { version: 5 }],
  ])("refuses an answer with %s", async (_, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    const outcome = await decide("contacts", "branch-2", 4, "key", {
      decision: "CLEAR",
      reasonCode: "PHONES_CONFIRMED",
      note: "",
    });
    expect(outcome).toEqual({ status: "refused", refusal: "unavailable" });
  });

  it("explains a refused decision", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(412, "version_conflict", null));
    const outcome = await decide("locations", "branch-1", 7, "key", {
      decision: "CLEAR",
      reasonCode: "LOCATION_CONFIRMED",
      note: "",
    });
    expect(outcome).toEqual({ status: "refused", refusal: "changed" });
  });
});

describe("refusals (03 §4.2, UX §29)", () => {
  it.each([
    [400, "validation_failed", "invalid"],
    [422, "idempotency_key_reused", "invalid"],
    [401, "unauthorized", "signed-out"],
    [403, FACTOR_REQUIRED, "factor-required"],
    [403, "consent_required", "consent-required"],
    [403, "conflict_of_interest", "conflict-of-interest"],
    [403, "forbidden", "forbidden"],
    [404, "not_found", "not-found"],
    [412, "version_conflict", "changed"],
    [429, "too_many_requests", "unavailable"],
    [500, "internal", "unavailable"],
  ])("%i %s → %s", (status, code, refusal) => {
    expect(branchRefusalOf(new ApiError(status, code, null))).toBe(refusal);
  });

  it("shows a missing If-Match as unavailable and warns of it: the page's fault", () => {
    expect(branchRefusalOf(new ApiError(428, "precondition_required", null))).toBe("unavailable");
    expect(warn).toHaveBeenCalledWith("Branch decision sent without If-Match");
  });

  it("shows anything that isn't the API's problem as unavailable", () => {
    expect(branchRefusalOf(new TypeError("Failed to fetch"))).toBe("unavailable");
    expect(warn).not.toHaveBeenCalled();
  });
});
