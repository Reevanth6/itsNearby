import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aProviderBranch } from "@/components/provider/branch/branch-fixtures";
import { ApiError, type CallGuard } from "@/lib/auth";
import {
  archiveBranch,
  publishBranch,
  setContacts,
  setServiceAreas,
  unpublishBranch,
} from "./branch-settings-api";

// ST-053 slice c2 (design §33.3, §33.10 items 6, 7; API-40.8, 40.9, 40.13, 40.14): the branch
// page's service-area, contact and publication writes, each at the version read and with the
// page's guard (S-56).

const auth = vi.hoisted(() => ({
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
  sendWithSession: auth.sendWithSession,
}));

function json(body: unknown): Response {
  return new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" } });
}

const guard: CallGuard = { signal: new AbortController().signal, userId: "user-1" };
const branch = { id: "a/b", version: 7 };
const PATH = "/v1/provider/branches/a%2Fb";
const radius = {
  kind: "RADIUS",
  radiusKm: 5,
  localityIds: null,
  aroundLocalityId: "loc-1",
  aroundLocality: { id: "loc-1", name: "Jayanagar", nameKn: null },
};
const phone = { kind: "PHONE", value: "+919876543210", isPrimary: true, isPublic: true };
let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.sendWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("the service area", () => {
  it("AC-c5: replaces the set at the version read; says if Bengaluru's edge cut it", async () => {
    const answer = {
      areas: [radius],
      generalizedSummary: { trimmed: true, areaKm2: 78 },
      version: 8,
    };
    auth.sendWithSession.mockResolvedValue(json(answer));
    const areas = [{ kind: "RADIUS" as const, radiusKm: 5 }];
    expect(await setServiceAreas(branch, areas, guard)).toEqual({
      status: "found",
      value: { areas: [radius], isTrimmed: true, version: 8 },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${PATH}/service-areas`,
      "PUT",
      { areas },
      { "If-Match": '"7"' },
      guard,
    );
  });

  it("keeps a refusal's code", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(422, "locality_boundary_missing", null));
    expect(await setServiceAreas(branch, [], guard)).toEqual({
      status: "refused",
      code: "locality_boundary_missing",
    });
  });

  it.each([
    ["no areas", { generalizedSummary: { trimmed: false }, version: 8 }],
    [
      "an area of another shape",
      { areas: [1], generalizedSummary: { trimmed: false }, version: 8 },
    ],
    ["no summary", { areas: [], version: 8 }],
    ["a summary without its flag", { areas: [], generalizedSummary: {}, version: 8 }],
    ["no version", { areas: [], generalizedSummary: { trimmed: false } }],
  ])("warns of and refuses an answer with %s", async (_, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    expect(await setServiceAreas(branch, [], guard)).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Branch answer could not be read");
  });
});

describe("the contacts", () => {
  it("AC-c7: replaces the set at the version read", async () => {
    auth.sendWithSession.mockResolvedValue(json({ contacts: [phone], version: 8 }));
    const contacts = [{ kind: "PHONE", value: "+919876543210", isPrimary: true }];
    expect(await setContacts(branch, contacts, guard)).toEqual({
      status: "found",
      value: { contacts: [phone], version: 8 },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${PATH}/contacts`,
      "PUT",
      { contacts },
      { "If-Match": '"7"' },
      guard,
    );
  });

  it.each([
    ["no contacts", { version: 8 }],
    ["a contact of another shape", { contacts: [{ kind: "PHONE" }], version: 8 }],
    ["no version", { contacts: [] }],
    ["not an object", "saved"],
  ])("warns of and refuses an answer with %s", async (_, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    expect(await setContacts(branch, [], guard)).toEqual({ status: "unavailable" });
  });
});

describe("publishing", () => {
  it("AC-c8: publishes with the key and the version read, keeping warnings' codes", async () => {
    const published = aProviderBranch({ status: "PUBLISHED", version: 8 });
    const warnings = [{ field: "hours", code: "hours_missing", message: "Add opening hours." }];
    auth.sendWithSession.mockResolvedValue(json({ branch: published, warnings }));
    expect(await publishBranch(branch, "key-1", guard)).toEqual({
      status: "found",
      value: { branch: published, warnings: ["hours_missing"] },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${PATH}/publish`,
      "POST",
      undefined,
      { "If-Match": '"7"', "Idempotency-Key": "key-1" },
      guard,
    );
  });

  it("AC-c8: a refused publish keeps every check the API lists", async () => {
    const checks = [
      { field: "contacts", code: "public_phone_missing", message: "Add a phone." },
      { field: "serviceAreas", code: "service_area_missing", message: "Set the areas." },
    ];
    auth.sendWithSession.mockRejectedValue(
      new ApiError(422, "invalid_state_transition", null, checks),
    );
    expect(await publishBranch(branch, "key-1", guard)).toEqual({
      status: "invalid",
      fields: checks,
    });
  });

  it("AC-c9: hides a branch with its reason at the version read", async () => {
    const hidden = aProviderBranch({ status: "HIDDEN", version: 8 });
    auth.sendWithSession.mockResolvedValue(json({ branch: hidden, warnings: [] }));
    expect(await unpublishBranch(branch, "OTHER", guard)).toEqual({
      status: "found",
      value: { branch: hidden, warnings: [] },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${PATH}/unpublish`,
      "POST",
      { reason: "OTHER" },
      { "If-Match": '"7"' },
      guard,
    );
  });

  it("AC-c9: archives a branch with its reason, an empty answer", async () => {
    auth.sendWithSession.mockResolvedValue(new Response(null, { status: 204 }));
    expect(await archiveBranch(branch, "MOVED", guard)).toEqual({ status: "found", value: null });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${PATH}/archive`,
      "POST",
      { reason: "MOVED" },
      { "If-Match": '"7"' },
      guard,
    );
  });

  it.each([
    ["no branch", { warnings: [] }],
    ["a branch of another shape", { branch: { id: "b" }, warnings: [] }],
    ["no warnings", { branch: aProviderBranch() }],
    ["a warning without a code", { branch: aProviderBranch(), warnings: [{ field: "hours" }] }],
    ["a warning that isn't one", { branch: aProviderBranch(), warnings: ["hours_missing"] }],
  ])("warns of and refuses a publication with %s", async (_, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    expect(await unpublishBranch(branch, "OTHER", guard)).toEqual({ status: "unavailable" });
  });
});
