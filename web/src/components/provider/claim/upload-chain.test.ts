import { beforeEach, describe, expect, it, vi } from "vitest";
import type { ClaimsOutcome } from "@/lib/claims-api";
import type { MediaState, PutResult, UploadTicket } from "@/lib/evidence-upload";
import { POLL_LIMIT_MS, resumeEvidence, uploadEvidence, type UploadStage } from "./upload-chain";

// ST-053 slice f (design §27.3, §28.1 A3/A4/A8; S-31, S-34; §30.1 items 3 and 5): one file's way.

const media = vi.hoisted(() => ({
  createUpload: vi.fn(),
  putFile: vi.fn(),
  completeUpload: vi.fn(),
  readMedia: vi.fn(),
  sha256Hex: vi.fn(() => Promise.resolve("ab".repeat(32))),
}));
vi.mock("@/lib/evidence-upload", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/evidence-upload")>()),
  ...media,
}));
const claims = vi.hoisted(() => ({ attachEvidence: vi.fn() }));
vi.mock("@/lib/claims-api", () => claims);
const ids = vi.hoisted(() => ({ next: 0 }));
vi.mock("@/lib/random-id", () => ({ randomId: () => `key-${(ids.next += 1)}` }));

const ticket: UploadTicket = {
  mediaId: "m-1",
  url: "http://localhost:9000/evidence/m-1",
  method: "PUT",
  headers: { "Content-Type": "application/pdf" },
  expiresAt: "2999-01-01T00:00:00Z",
};

const found = <T>(value: T): ClaimsOutcome<T> => ({ status: "found", value });
const state = (processingStatus: string): ClaimsOutcome<MediaState> =>
  found({
    id: "m-1",
    processingStatus,
    blockReason: processingStatus === "BLOCKED" ? "malware_detected" : null,
  });

function pdf(size = 3, type = "application/pdf"): File {
  const file = new File([new Uint8Array(size)], "bill.pdf", { type });
  return file;
}

const request = (overrides = {}) => ({
  claimId: "c-1",
  businessId: "b-1",
  evidenceType: "UTILITY_BILL",
  file: pdf(),
  reference: null,
  ticketKey: "file-key",
  ...overrides,
});

let task: AbortController;
let stages: [UploadStage, number][];
let waits: number[];

function context() {
  return {
    signal: task.signal,
    userId: "u-1",
    onStage: (stage: UploadStage, percent: number) => stages.push([stage, percent]),
    wait: (milliseconds: number) => {
      waits.push(milliseconds);
      return Promise.resolve();
    },
  };
}

beforeEach(() => {
  task = new AbortController();
  stages = [];
  waits = [];
  ids.next = 0;
  vi.spyOn(console, "warn").mockImplementation(() => {});
  media.createUpload.mockReset().mockResolvedValue(found(ticket));
  media.putFile
    .mockReset()
    .mockImplementation((_t, _b, options: { onProgress: (n: number) => void }) => {
      options.onProgress(50);
      return Promise.resolve<PutResult>("uploaded");
    });
  media.completeUpload.mockReset().mockResolvedValue(state("UPLOADED"));
  media.readMedia.mockReset().mockResolvedValue(state("READY"));
  claims.attachEvidence.mockReset().mockResolvedValue(found({ id: "e-1" }));
});

describe("a file that goes through", () => {
  it("asks for a ticket, sends the hashed bytes, completes, waits, attaches", async () => {
    expect(await uploadEvidence(request(), context())).toEqual({ kind: "added" });
    const guard = { signal: task.signal, userId: "u-1" };
    expect(media.createUpload).toHaveBeenCalledWith(
      { businessId: "b-1", mimeType: "application/pdf", sizeBytes: 3, rightsAttestation: true },
      "file-key",
      guard,
    );
    const [, bytes, options] = media.putFile.mock.calls[0];
    expect((bytes as ArrayBuffer).byteLength).toBe(3);
    expect(media.sha256Hex).toHaveBeenCalledWith(bytes);
    expect(options).toMatchObject({ trustedOrigin: "http://localhost:9000", signal: task.signal });
    expect(media.completeUpload).toHaveBeenCalledWith("m-1", "ab".repeat(32), guard);
    expect(media.readMedia).toHaveBeenCalledWith("m-1", guard);
    expect(claims.attachEvidence).toHaveBeenCalledWith(
      "c-1",
      { evidenceType: "UTILITY_BILL", mediaAssetId: "m-1", reference: null },
      guard,
    );
    expect(stages).toEqual([
      ["preparing", 0],
      ["uploading", 0],
      ["uploading", 50],
      ["checking", 100],
    ]);
  });

  it("attaches at once when the scan finished before the complete answered", async () => {
    media.completeUpload.mockResolvedValue(state("READY"));
    expect(await uploadEvidence(request(), context())).toEqual({ kind: "added" });
    expect(media.readMedia).not.toHaveBeenCalled();
  });

  it("sends a GST certificate's GSTIN with it", async () => {
    await uploadEvidence(
      request({ evidenceType: "GST_CERTIFICATE", reference: "29ABCDE1234F1Z5" }),
      context(),
    );
    expect(claims.attachEvidence.mock.calls[0][1]).toEqual({
      evidenceType: "GST_CERTIFICATE",
      mediaAssetId: "m-1",
      reference: "29ABCDE1234F1Z5",
    });
  });
});

describe("the checks before anything is sent (S-35)", () => {
  it.each([
    ["a file over 10 MB", request({ file: pdf(10 * 1024 * 1024 + 1) }), "tooBig"],
    ["a document of another type", request({ file: pdf(3, "text/plain") }), "wrongType"],
    ["a PDF as the shop photo", request({ evidenceType: "STOREFRONT_PHOTO" }), "wrongTypePhoto"],
    ["a PDF as the work photo", request({ evidenceType: "WORK_PHOTO" }), "wrongTypePhoto"],
  ])("refuses %s, asking the API nothing", async (_, picked, problem) => {
    expect(await uploadEvidence(picked, context())).toEqual({ kind: "problem", problem });
    expect(media.createUpload).not.toHaveBeenCalled();
  });
});

describe("the ticket's refusals", () => {
  it.each([
    [
      { status: "rate-limited", retryAfterSeconds: 3600 },
      { kind: "problem", problem: "dailyLimit" },
    ],
    [{ status: "too-large" }, { kind: "problem", problem: "tooBig" }],
    [{ status: "wrong-type" }, { kind: "problem", problem: "wrongType" }],
    [{ status: "offline" }, { kind: "problem", problem: "connectionLost" }],
    [{ status: "unavailable" }, { kind: "problem", problem: "failed" }],
    [{ status: "signed-out" }, { kind: "signed-out" }],
  ])("reads %o", async (refusal, end) => {
    media.createUpload.mockResolvedValue(refusal);
    expect(await uploadEvidence(request(), context())).toEqual(end);
    expect(media.putFile).not.toHaveBeenCalled();
  });

  it("names the photo's types when the API refuses a photo's type", async () => {
    media.createUpload.mockResolvedValue({ status: "wrong-type" });
    const photo = request({ evidenceType: "STOREFRONT_PHOTO", file: pdf(3, "image/png") });
    expect(await uploadEvidence(photo, context())).toEqual({
      kind: "problem",
      problem: "wrongTypePhoto",
    });
  });

  it("is aborted, not a failure, when the task was cancelled during the call", async () => {
    media.createUpload.mockImplementation(() => {
      task.abort();
      return Promise.resolve({ status: "offline" });
    });
    expect(await uploadEvidence(request(), context())).toEqual({ kind: "aborted" });
  });
});

describe("the PUT", () => {
  it("asks once more with a new key when the link expired (A3), then goes on", async () => {
    media.putFile.mockResolvedValueOnce("expired").mockResolvedValueOnce("uploaded");
    expect(await uploadEvidence(request(), context())).toEqual({ kind: "added" });
    expect(media.createUpload.mock.calls.map((call) => call[1])).toEqual(["file-key", "key-1"]);
  });

  it("S-51: a Try again after a lost ticket answer asks with the file's same key", async () => {
    media.createUpload.mockResolvedValueOnce({ status: "offline" });
    const picked = request();
    await uploadEvidence(picked, context());
    expect(await uploadEvidence(picked, context())).toEqual({ kind: "added" });
    expect(media.createUpload.mock.calls.map((call) => call[1])).toEqual(["file-key", "file-key"]);
  });

  it("gives up after a second expired link", async () => {
    media.putFile.mockResolvedValue("expired");
    expect(await uploadEvidence(request(), context())).toEqual({
      kind: "problem",
      problem: "failed",
    });
    expect(media.createUpload).toHaveBeenCalledTimes(2);
  });

  it.each([
    ["failed", { kind: "problem", problem: "connectionLost" }],
    ["aborted", { kind: "aborted" }],
    ["refused", { kind: "problem", problem: "failed" }],
  ])("ends a PUT that %s", async (result, end) => {
    media.putFile.mockResolvedValue(result);
    expect(await uploadEvidence(request(), context())).toEqual(end);
    expect(media.completeUpload).not.toHaveBeenCalled();
  });

  it("warns, without the URL, of a ticket for another store", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    media.putFile.mockResolvedValue("refused");
    await uploadEvidence(request(), context());
    expect(warn).toHaveBeenCalledWith("Upload refused: the store isn't the trusted one");
    expect(JSON.stringify(warn.mock.calls)).not.toContain("localhost:9000");
  });

  it("sends nothing once the task was cancelled while the file was read", async () => {
    media.sha256Hex.mockImplementationOnce(() => {
      task.abort();
      return Promise.resolve("ab");
    });
    expect(await uploadEvidence(request(), context())).toEqual({ kind: "aborted" });
    expect(media.createUpload).not.toHaveBeenCalled();
  });
});

describe("the scan (A8)", () => {
  it.each([
    ["BLOCKED, never saying why", "BLOCKED", { kind: "problem", problem: "blocked" }],
    ["FAILED", "FAILED", { kind: "problem", problem: "failed" }],
  ])("stops at %s from the complete", async (_, status, end) => {
    media.completeUpload.mockResolvedValue(state(status));
    expect(await uploadEvidence(request(), context())).toEqual(end);
    expect(claims.attachEvidence).not.toHaveBeenCalled();
  });

  it.each([
    [{ status: "not-found" }, { kind: "problem", problem: "failed" }],
    [{ status: "signed-out" }, { kind: "signed-out" }],
    [{ status: "offline" }, { kind: "problem", problem: "connectionLost" }],
  ])("ends on a complete that is %o", async (refusal, end) => {
    media.completeUpload.mockResolvedValue(refusal);
    expect(await uploadEvidence(request(), context())).toEqual(end);
  });

  it("waits 1, 2 and 4 seconds, then every 5, through lost answers, until READY", async () => {
    media.readMedia
      .mockResolvedValueOnce(state("UPLOADED"))
      .mockResolvedValueOnce({ status: "offline" })
      .mockResolvedValueOnce(state("UPLOADED"))
      .mockResolvedValueOnce({ status: "unavailable" })
      .mockResolvedValueOnce(state("READY"));
    expect(await uploadEvidence(request(), context())).toEqual({ kind: "added" });
    expect(waits).toEqual([1_000, 2_000, 4_000, 5_000, 5_000]);
  });

  it("stops at BLOCKED, or a purged file (404), while waiting", async () => {
    media.readMedia.mockResolvedValueOnce(state("BLOCKED"));
    expect(await uploadEvidence(request(), context())).toEqual({
      kind: "problem",
      problem: "blocked",
    });
    media.readMedia.mockResolvedValueOnce({ status: "not-found" });
    expect(await uploadEvidence(request(), context())).toEqual({
      kind: "problem",
      problem: "failed",
    });
  });

  it("stops at a sign-out while waiting", async () => {
    media.readMedia.mockResolvedValue({ status: "signed-out" });
    expect(await uploadEvidence(request(), context())).toEqual({ kind: "signed-out" });
  });

  it("says it is still checking after 2 minutes of a scan that doesn't end", async () => {
    media.readMedia.mockResolvedValue(state("UPLOADED"));
    expect(await uploadEvidence(request(), context())).toEqual({
      kind: "still-checking",
      mediaId: "m-1",
    });
    const waitedMs = waits.reduce((sum, wait) => sum + wait, 0);
    expect(waitedMs).toBeGreaterThanOrEqual(POLL_LIMIT_MS);
    expect(waitedMs - waits[waits.length - 1]).toBeLessThan(POLL_LIMIT_MS);
  });

  it("stops waiting once the task is cancelled", async () => {
    media.readMedia.mockImplementation(() => {
      task.abort();
      return Promise.resolve(state("UPLOADED"));
    });
    expect(await uploadEvidence(request(), context())).toEqual({ kind: "aborted" });
    expect(media.readMedia).toHaveBeenCalledTimes(1);
  });

  it("checks again from Refresh, then attaches", async () => {
    expect(await resumeEvidence(request(), "m-1", context())).toEqual({ kind: "added" });
    expect(stages).toEqual([["checking", 100]]);
  });
});

describe("the attach", () => {
  it.each(["offline", "unavailable"])(
    "says the file may be attached after %s (S-7)",
    async (status) => {
      claims.attachEvidence.mockResolvedValue({ status });
      expect(await uploadEvidence(request(), context())).toMatchObject({
        kind: "problem",
        mayBeAttached: true,
      });
    },
  );

  it("says so when it is cancelled on its way (S-7)", async () => {
    claims.attachEvidence.mockImplementation(() => {
      task.abort();
      return Promise.resolve({ status: "offline" });
    });
    expect(await uploadEvidence(request(), context())).toEqual({
      kind: "aborted",
      mayBeAttached: true,
    });
  });

  it.each([
    [{ status: "refused", code: "conflict" }, { kind: "claim-changed" }],
    [{ status: "refused", code: "invalid_state_transition" }, { kind: "claim-changed" }],
    [{ status: "not-found" }, { kind: "claim-changed" }],
    [
      { status: "invalid", fields: [] },
      { kind: "problem", problem: "failed" },
    ],
    [{ status: "signed-out" }, { kind: "signed-out" }],
  ])("reads %o", async (refusal, end) => {
    claims.attachEvidence.mockResolvedValue(refusal);
    expect(await uploadEvidence(request(), context())).toEqual(end);
  });
});

describe("the real wait", () => {
  it("waits its time, or ends early when the task is cancelled", async () => {
    vi.useFakeTimers();
    media.readMedia.mockResolvedValue(state("READY"));
    const own = { ...context(), wait: undefined };
    const waiting = resumeEvidence(request(), "m-1", own);
    await vi.advanceTimersByTimeAsync(1_000);
    expect(await waiting).toEqual({ kind: "added" });
    const cancelled = resumeEvidence(request(), "m-1", own);
    task.abort();
    expect(await cancelled).toEqual({ kind: "aborted" });
    vi.useRealTimers();
  });
});
