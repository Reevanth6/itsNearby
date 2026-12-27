import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aGrievance, aSummary } from "@/components/admin/grievances/fixtures";
import { ApiError } from "@/lib/auth";
import { FACTOR_REQUIRED } from "@/lib/staff-factor";
import {
  acknowledgeGrievance,
  decideGrievance,
  grievanceRefusalOf,
  listGrievances,
  readGrievance,
  revealContact,
  takeGrievance,
} from "./grievance-admin-api";

// API-90.21, OPS-01.7 (ST-080 slice 3b): the console's client for the grievance queue.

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
vi.mock("@/lib/random-id", () => ({ randomId: () => "key-1" }));

function json(body: unknown): Response {
  return new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" } });
}

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("reads", () => {
  it("lists tickets with no filter", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [aSummary()], nextCursor: null }));
    expect(await listGrievances({ status: "", isBreachedOnly: false }, null)).toEqual({
      status: "done",
      value: { items: [aSummary()], nextCursor: null },
    });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/grievances?");
  });

  it("lists tickets with every filter and the cursor", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [], nextCursor: null }));
    await listGrievances({ status: "RECEIVED", isBreachedOnly: true }, "next");
    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/admin/grievances?status=RECEIVED&slaBreach=true&cursor=next",
    );
  });

  it("reads one ticket", async () => {
    auth.getWithSession.mockResolvedValue(json(aGrievance()));
    expect(await readGrievance("a/b")).toEqual({ status: "done", value: aGrievance() });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/grievances/a%2Fb");
  });

  it.each([
    ["not an object", "text"],
    ["a list with a bad item", { items: [{ id: 1 }] }],
    ["no list", { items: null }],
  ])("calls a page that is %s unavailable", async (_case, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await listGrievances({ status: "", isBreachedOnly: false }, null)).toEqual({
      status: "refused",
      refusal: "unavailable",
    });
    expect(console.warn).toHaveBeenCalled();
  });

  it.each([
    ["no summary", { history: [] }],
    ["a summary of the wrong shape", { summary: { id: "x", ticketNumber: "t" }, history: [] }],
    ["a summary with no ticket number", { summary: { id: "x", version: 1 }, history: [] }],
    ["no history", { summary: aSummary() }],
  ])("calls a ticket with %s unavailable", async (_case, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readGrievance("g")).toEqual({ status: "refused", refusal: "unavailable" });
  });
});

describe("actions", () => {
  beforeEach(() => auth.sendWithSession.mockResolvedValue(json(aGrievance())));

  it("takes a ticket, over a colleague when asked", async () => {
    await takeGrievance("g", 3, true);
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/grievances/g/assign",
      "POST",
      { reassign: true },
      { "Idempotency-Key": "key-1", "If-Match": '"3"' },
    );
  });

  it("acknowledges a ticket", async () => {
    expect(await acknowledgeGrievance("g", 4)).toEqual({ status: "done", value: aGrievance() });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/grievances/g/acknowledge",
      "POST",
      {},
      { "Idempotency-Key": "key-1", "If-Match": '"4"' },
    );
  });

  it("sends a decision trimmed, with no linked case when none is given", async () => {
    await decideGrievance("g", 5, {
      outcome: "REJECTED",
      reasonCode: "DUPLICATE",
      note: "  Same as GRV-1.  ",
      linkedModerationCaseId: "  ",
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/grievances/g/decision",
      "POST",
      {
        outcome: "REJECTED",
        reasonCode: "DUPLICATE",
        note: "Same as GRV-1.",
        linkedModerationCaseId: null,
      },
      { "Idempotency-Key": "key-1", "If-Match": '"5"' },
    );
  });

  it("sends the linked case when one is given", async () => {
    await decideGrievance("g", 5, {
      outcome: "RESOLVED",
      reasonCode: "CONTENT_REMOVED",
      note: "Removed the photo.",
      linkedModerationCaseId: " case-7 ",
    });
    expect(auth.sendWithSession.mock.calls[0][2]).toMatchObject({
      linkedModerationCaseId: "case-7",
    });
  });

  it("reveals the contacts with the reason trimmed", async () => {
    auth.sendWithSession.mockResolvedValue(json({ email: "a@example.com", phone: null }));
    expect(await revealContact("g", "  To call them back.  ")).toEqual({
      status: "done",
      value: { email: "a@example.com", phone: null },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/grievances/g/reveal-contact",
      "POST",
      { reason: "To call them back." },
    );
  });

  it.each([
    ["not an object", 1],
    ["no phone", { email: null }],
  ])("calls contacts that are %s unavailable", async (_case, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    expect(await revealContact("g", "To call them back.")).toEqual({
      status: "refused",
      refusal: "unavailable",
    });
  });
});

describe("grievanceRefusalOf", () => {
  it.each([
    [400, "validation_failed", "invalid"],
    [401, "unauthorized", "signed-out"],
    [403, FACTOR_REQUIRED, "factor-required"],
    [403, "conflict_of_interest", "conflict-of-interest"],
    [403, "forbidden", "forbidden"],
    [403, "consent_required", "unavailable"], // BUG-038
    [404, "not_found", "not-found"],
    [409, "grievance_assigned_to_other", "held-by-other"],
    [409, "grievance_not_held", "take-first"],
    [409, "invalid_transition", "not-now"],
    [410, "gone", "removed"],
    [412, "precondition_failed", "changed"],
    [422, "assignee_not_staff", "not-staff"],
    [429, "rate_limited", "too-many"],
    [500, "internal", "unavailable"],
  ])("reads %i %s as %s", (status, code, refusal) => {
    expect(grievanceRefusalOf(new ApiError(status, code, null))).toBe(refusal);
  });

  it("turns a refused call into its meaning", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(412, "precondition_failed", null));
    expect(await acknowledgeGrievance("g", 1)).toEqual({ status: "refused", refusal: "changed" });
  });

  it("reads anything else as unavailable", () => {
    expect(grievanceRefusalOf(new TypeError("offline"))).toBe("unavailable");
  });
});
