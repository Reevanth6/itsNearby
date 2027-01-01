import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aCase, summaryItem } from "@/components/admin/verification/fixtures";
import { ApiError } from "@/lib/auth";
import { FACTOR_REQUIRED } from "@/lib/staff-factor";
import {
  decide,
  deleteEvidence,
  escalate,
  linkClaim,
  listCases,
  openEvidence,
  readCase,
  readSummary,
  refusalOf,
  takeCase,
} from "./verification-api";

// API-90.1–90.4 (ST-052 slice 3): the console's client for the verification queue.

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

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("reads", () => {
  it("reads the summary per queue", async () => {
    const summary = {
      queues: [{ queue: "STANDARD", onTrack: 1, dueSoon: 0, breached: 0, unassigned: 1 }],
    };
    auth.getWithSession.mockResolvedValue(json(summary));
    expect(await readSummary()).toEqual({ status: "done", value: summary });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/verification/summary");
  });

  it("lists cases with only the filters set", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [summaryItem], nextCursor: "next" }));
    const outcome = await listCases({ queue: "APPEAL", assignee: "me" }, "abc");
    expect(outcome).toEqual({
      status: "done",
      value: { items: [summaryItem], nextCursor: "next" },
    });
    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/admin/verification/cases?queue=APPEAL&assignee=me&cursor=abc",
    );

    await listCases({ queue: "", assignee: "" }, null);
    expect(auth.getWithSession).toHaveBeenLastCalledWith("/v1/admin/verification/cases?");
  });

  it("reads one case", async () => {
    auth.getWithSession.mockResolvedValue(json(aCase()));
    expect(await readCase("case/1")).toEqual({ status: "done", value: aCase() });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/verification/cases/case%2F1");
  });

  it.each([
    ["summary", () => readSummary(), { queues: "no" }],
    ["page", () => listCases({ queue: "", assignee: "" }, null), { items: [{ caseId: 1 }] }],
    ["case", () => readCase("case-1"), { ...aCase(), claim: { version: "3" } }],
    ["case without parts", () => readCase("case-1"), null],
  ])(
    "shows an answer of another shape (%s) as unavailable, with a warning",
    async (_, read, body) => {
      auth.getWithSession.mockResolvedValue(json(body));
      expect(await read()).toEqual({ status: "refused", refusal: "unavailable" });
      expect(console.warn).toHaveBeenCalled();
    },
  );
});

describe("actions", () => {
  it("takes a case once, with an idempotency key", async () => {
    auth.sendWithSession.mockResolvedValue(json(summaryItem));
    expect(await takeCase("case-1", true)).toEqual({ status: "done", value: summaryItem });
    const [path, method, body, headers] = auth.sendWithSession.mock.calls[0];
    expect([path, method, body]).toEqual([
      "/v1/admin/verification/case-1/assign",
      "POST",
      { reassign: true },
    ]);
    expect(headers?.["Idempotency-Key"]).toMatch(/^[0-9a-f-]{36}$/);
  });

  it("decides naming the claim version, with empty notes sent as none", async () => {
    auth.sendWithSession.mockResolvedValue(json(aCase()));
    const decision = {
      decision: "APPROVE",
      reasonCode: "DOCUMENTS_VERIFIED",
      note: "  ",
      internalNote: "",
      evidenceDecisions: [{ evidenceId: "evidence-1", status: "ACCEPTED" }],
    };
    expect(await decide("case-1", 3, decision)).toEqual({ status: "done", value: aCase() });
    const [path, , body, headers] = auth.sendWithSession.mock.calls[0];
    expect(path).toBe("/v1/admin/verification/case-1/decision");
    expect(body).toEqual({ ...decision, note: null, internalNote: null });
    expect(headers?.["If-Match"]).toBe('"3"');
  });

  it("sends trimmed notes", async () => {
    auth.sendWithSession.mockResolvedValue(json(aCase()));
    const decision = {
      decision: "REJECT",
      reasonCode: "OTHER",
      note: " Why ",
      internalNote: " Staff ",
      evidenceDecisions: [],
    };
    await decide("case-1", 3, decision);
    expect(auth.sendWithSession.mock.calls[0][2]).toMatchObject({
      note: "Why",
      internalNote: "Staff",
    });
  });
});

describe("escalate and link (AD-03)", () => {
  it("escalates naming the claim version, with the note trimmed", async () => {
    auth.sendWithSession.mockResolvedValue(json(aCase()));
    const outcome = await escalate("case-1", 3, { reasonCode: "OTHER", note: " Needs an admin. " });
    expect(outcome).toEqual({ status: "done", value: aCase() });
    const [path, method, body, headers] = auth.sendWithSession.mock.calls[0];
    expect([path, method, body]).toEqual([
      "/v1/admin/verification/case-1/escalate",
      "POST",
      { reasonCode: "OTHER", note: "Needs an admin." },
    ]);
    expect(headers?.["If-Match"]).toBe('"3"');
    expect(headers?.["Idempotency-Key"]).toMatch(/^[0-9a-f-]{36}$/);
  });

  it("links to a listing naming the claim version", async () => {
    auth.sendWithSession.mockResolvedValue(json(aCase()));
    await linkClaim("case-1", 4, { businessId: "business-9", note: " Same shop. " });
    const [path, , body, headers] = auth.sendWithSession.mock.calls[0];
    expect(path).toBe("/v1/admin/verification/case-1/link");
    expect(body).toEqual({ businessId: "business-9", note: "Same shop." });
    expect(headers?.["If-Match"]).toBe('"4"');
  });
});

describe("evidence", () => {
  it("reveals a reference", async () => {
    auth.sendWithSession.mockResolvedValue(json({ reference: "29ABCDE1234F1Z5", viewId: null }));
    expect(await openEvidence("case-1", "evidence-1", "reference")).toEqual({
      status: "done",
      value: { kind: "reference", reference: "29ABCDE1234F1Z5" },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/verification/cases/case-1/evidence/evidence-1/view",
      "POST",
      { reveal: "reference" },
    );
  });

  it("shows an empty reference when none came", async () => {
    auth.sendWithSession.mockResolvedValue(json({ reference: null, viewId: null }));
    expect(await openEvidence("case-1", "evidence-1", "reference")).toEqual({
      status: "done",
      value: { kind: "reference", reference: "" },
    });
  });

  it("opens a file through the API into a blob URL", async () => {
    const createObjectURL = vi.fn(() => "blob:file");
    vi.stubGlobal("URL", Object.assign(URL, { createObjectURL }));
    auth.sendWithSession.mockResolvedValue(json({ reference: null, viewId: "view-1" }));
    auth.getWithSession.mockResolvedValue(
      new Response(new Blob(["x"]), { headers: { "Content-Type": "image/png" } }),
    );
    expect(await openEvidence("case-1", "evidence-1", "file")).toEqual({
      status: "done",
      value: { kind: "file", url: "blob:file", mimeType: "image/png" },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(expect.any(String), "POST", {});
    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/admin/verification/cases/case-1/evidence/evidence-1/content?view=view-1",
    );
  });

  it("shows a file answer with no view as unavailable, asking for no content", async () => {
    auth.sendWithSession.mockResolvedValue(json({ reference: null, viewId: null }));
    expect(await openEvidence("case-1", "evidence-1", "file")).toEqual({
      status: "refused",
      refusal: "unavailable",
    });
    expect(auth.getWithSession).not.toHaveBeenCalled();
  });

  it("gives no URL to a file of a type it doesn't show", async () => {
    const createObjectURL = vi.fn(() => "blob:svg");
    vi.stubGlobal("URL", Object.assign(URL, { createObjectURL }));
    auth.sendWithSession.mockResolvedValue(json({ reference: null, viewId: "view-1" }));
    auth.getWithSession.mockResolvedValue(
      new Response("<svg/>", { headers: { "Content-Type": "image/svg+xml" } }),
    );
    expect(await openEvidence("case-1", "evidence-1", "file")).toEqual({
      status: "done",
      value: { kind: "not-shown", mimeType: "image/svg+xml" },
    });
    expect(createObjectURL).not.toHaveBeenCalled();
  });
});

describe("deleting a file that shows an Aadhaar number (API-90.2b)", () => {
  it("names the file and the one reason, with an idempotency key", async () => {
    auth.sendWithSession.mockResolvedValue(json(aCase()));
    expect(await deleteEvidence("case-1", "evidence-1")).toEqual({
      status: "done",
      value: aCase(),
    });
    const [path, method, body, headers] = auth.sendWithSession.mock.calls[0];
    expect([path, method, body]).toEqual([
      "/v1/admin/verification/cases/case-1/evidence/evidence-1/delete",
      "POST",
      { reasonCode: "SHOWS_AADHAAR" },
    ]);
    expect(headers?.["Idempotency-Key"]).toMatch(/^[0-9a-f-]{36}$/);
  });
});

describe("refusals", () => {
  it.each([
    [new ApiError(400, "validation_failed", null), "invalid"],
    [new ApiError(401, "unauthorized", null), "signed-out"],
    [new ApiError(403, FACTOR_REQUIRED, null), "factor-required"],
    [new ApiError(403, "consent_required", null), "consent-required"],
    [new ApiError(403, "conflict_of_interest", null), "conflict-of-interest"],
    [new ApiError(403, "forbidden", null), "forbidden"],
    [new ApiError(404, "not_found", null), "not-found"],
    [new ApiError(409, "conflict", null), "taken"],
    [new ApiError(409, "evidence_not_opened", null), "not-opened"],
    [new ApiError(409, "evidence_deleted", null), "evidence-deleted"],
    [new ApiError(410, "gone", null), "purged"],
    [new ApiError(412, "precondition_failed", null), "changed"],
    [new ApiError(422, "invalid_state", null), "not-now"],
    [new ApiError(409, "ownership_transfer_required", null), "listing-verified"],
    [new ApiError(422, "not_a_link_candidate", null), "not-a-match"],
    [new ApiError(422, "link_target_not_claimable", null), "already-claimed"],
    [new ApiError(422, "category_closed", null), "closed-category"],
    [new ApiError(429, "rate_limited", 5), "too-many"],
    [new ApiError(503, "unavailable", null), "unavailable"],
    [new Error("network"), "unavailable"],
  ])("explains %o as %s", (error, refusal) => {
    expect(refusalOf(error)).toBe(refusal);
  });

  it("returns a refusal when the call fails", async () => {
    auth.getWithSession.mockRejectedValue(new ApiError(404, "not_found", null));
    expect(await readCase("case-1")).toEqual({ status: "refused", refusal: "not-found" });
  });
});
