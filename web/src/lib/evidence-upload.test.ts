import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  acceptedTypes,
  completeUpload,
  configuredUploadOrigin,
  createUpload,
  EVIDENCE_MAX_BYTES,
  fileProblem,
  isTrustedUploadUrl,
  putFile,
  putTimeoutMs,
  readMedia,
  sha256Hex,
  type UploadTicket,
} from "./evidence-upload";

// ST-053 slice f (design §27.1, §28.1 A3/A5/A6/A8; S-31, S-34, S-35; §30 item 2, §30.1 item 5).

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string, guard?: unknown) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body?: unknown,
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

const STORE = "http://localhost:9000";
const guard = { signal: new AbortController().signal, userId: "u-1" };

function aTicket(overrides: Partial<UploadTicket> = {}): UploadTicket {
  return {
    mediaId: "m-1",
    url: `${STORE}/evidence/m-1?X-Amz-Signature=abc`,
    method: "PUT",
    headers: { "Content-Type": "application/pdf" },
    expiresAt: "2026-12-20T10:10:00Z",
    ...overrides,
  };
}

/** An XMLHttpRequest that does what each test tells it, and records what it was asked. */
class FakeRequest {
  static last: FakeRequest | null = null;
  static respond: (request: FakeRequest) => void = () => {};
  method = "";
  url = "";
  withCredentials = true;
  timeout = 0;
  status = 0;
  responseURL = "";
  headers: Record<string, string> = {};
  body: unknown = null;
  upload: { onprogress: ((event: ProgressEvent) => void) | null } = { onprogress: null };
  onload: (() => void) | null = null;
  onerror: (() => void) | null = null;
  ontimeout: (() => void) | null = null;
  onabort: (() => void) | null = null;
  constructor() {
    FakeRequest.last = this;
  }
  open(method: string, url: string) {
    this.method = method;
    this.url = url;
  }
  setRequestHeader(name: string, value: string) {
    this.headers[name] = value;
  }
  send(body: unknown) {
    this.body = body;
    FakeRequest.respond(this);
  }
  abort() {
    this.onabort?.();
  }
  answer(status: number, responseURL = this.url) {
    this.status = status;
    this.responseURL = new URL(responseURL).href;
    this.onload?.();
  }
}

const now = () => Date.parse("2026-12-20T10:00:00Z");

function put(ticket = aTicket(), signal = new AbortController().signal) {
  const onProgress = vi.fn<(percent: number) => void>();
  const bytes = new Uint8Array([1, 2, 3]).buffer;
  const result = putFile(ticket, bytes, { signal, trustedOrigin: STORE, onProgress, now });
  return { result, onProgress, bytes };
}

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  vi.spyOn(console, "warn").mockImplementation(() => {});
  FakeRequest.last = null;
  FakeRequest.respond = (request) => request.answer(200);
  vi.stubGlobal("XMLHttpRequest", FakeRequest);
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.unstubAllEnvs();
  vi.restoreAllMocks();
});

describe("the file checks before anything is asked (S-35)", () => {
  const file = (type: string, size: number) => {
    const picked = new File(["x"], "bill.pdf", { type });
    Object.defineProperty(picked, "size", { value: size });
    return picked;
  };

  it("accepts a PDF, JPG or PNG document and a JPG or PNG photo, up to 10 MB", () => {
    expect(fileProblem(file("application/pdf", EVIDENCE_MAX_BYTES), "UTILITY_BILL")).toBeNull();
    expect(fileProblem(file("image/png", 10), "STOREFRONT_PHOTO")).toBeNull();
    expect(acceptedTypes("STOREFRONT_PHOTO")).toEqual(["image/jpeg", "image/png"]);
    expect(acceptedTypes("WORK_PHOTO")).toEqual(["image/jpeg", "image/png"]);
    expect(acceptedTypes("GST_CERTIFICATE")).toEqual([
      "application/pdf",
      "image/jpeg",
      "image/png",
    ]);
  });

  it.each([
    ["a PDF as the photo", "application/pdf", 10, "STOREFRONT_PHOTO", "wrong-type"],
    ["a PDF as the work photo", "application/pdf", 10, "WORK_PHOTO", "wrong-type"],
    ["a file of no known type", "", 10, "UTILITY_BILL", "wrong-type"],
    ["a HEIC photo", "image/heic", 10, "STOREFRONT_PHOTO", "wrong-type"],
    ["a file over 10 MB", "application/pdf", EVIDENCE_MAX_BYTES + 1, "UTILITY_BILL", "too-big"],
    ["an empty file", "image/jpeg", 0, "UTILITY_BILL", "too-big"],
  ])("refuses %s", (_, type, size, evidenceType, expected) => {
    expect(fileProblem(file(type, size), evidenceType)).toBe(expected);
  });
});

describe("the media calls", () => {
  it("asks for a ticket with the attestation, business and key, for this person (A5)", async () => {
    auth.sendWithSession.mockResolvedValue(
      json({
        mediaId: "m-1",
        upload: {
          url: aTicket().url,
          method: "PUT",
          headers: { "Content-Type": "application/pdf" },
          expiresAt: aTicket().expiresAt,
          extra: "dropped",
        },
      }),
    );
    const upload = {
      businessId: "b-1",
      mimeType: "application/pdf",
      sizeBytes: 3,
      rightsAttestation: true as const,
    };
    expect(await createUpload(upload, "key-1", guard)).toEqual({
      status: "found",
      value: aTicket(),
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/media/uploads",
      "POST",
      { purpose: "CLAIM_EVIDENCE", ...upload },
      { "Idempotency-Key": "key-1" },
      guard,
    );
  });

  it.each([
    ["no upload", { mediaId: "m" }],
    ["a method other than PUT", { mediaId: "m", upload: { ...aTicket(), method: "POST" } }],
    ["headers that aren't text", { mediaId: "m", upload: { ...aTicket(), headers: { a: 1 } } }],
    ["no expiry", { mediaId: "m", upload: { url: "u", method: "PUT", headers: {} } }],
    ["no media id", { upload: aTicket() }],
  ])("is unavailable for a ticket with %s", async (_, body) => {
    auth.sendWithSession.mockResolvedValue(json(body));
    const upload = {
      businessId: "b",
      mimeType: "image/png",
      sizeBytes: 1,
      rightsAttestation: true as const,
    };
    expect(await createUpload(upload, "k", guard)).toEqual({ status: "unavailable" });
  });

  it("completes with the hash and no AI, and reads the scan's state, for this person", async () => {
    const state = { id: "m/1", processingStatus: "UPLOADED", blockReason: null };
    auth.sendWithSession.mockResolvedValue(json({ ...state, variants: [] }));
    expect(await completeUpload("m/1", "ab", guard)).toEqual({ status: "found", value: state });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/media/m%2F1/complete",
      "POST",
      { sha256: "ab", requestAi: false },
      undefined,
      guard,
    );
    const blocked = { id: "m/1", processingStatus: "BLOCKED", blockReason: "malware_detected" };
    auth.getWithSession.mockResolvedValue(json(blocked));
    expect(await readMedia("m/1", guard)).toEqual({ status: "found", value: blocked });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/media/m%2F1", guard);
  });

  it.each([
    ["no status", { id: "m", blockReason: null }],
    ["a block reason that isn't text", { id: "m", processingStatus: "BLOCKED", blockReason: 1 }],
    ["no id", { processingStatus: "READY", blockReason: null }],
    ["nothing", null],
  ])("is unavailable for a state with %s", async (_, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readMedia("m", guard)).toEqual({ status: "unavailable" });
  });

  it("hashes the bytes as 64 hex digits", async () => {
    expect(await sha256Hex(new TextEncoder().encode("abc").buffer as ArrayBuffer)).toBe(
      "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
    );
  });
});

describe("the trusted store (S-31)", () => {
  it("is the build's setting, or the local store", () => {
    expect(configuredUploadOrigin()).toBe(STORE);
    vi.stubEnv("NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN", "https://evidence.example/bucket");
    expect(configuredUploadOrigin()).toBe("https://evidence.example");
  });

  it.each([
    [`${STORE}/evidence/m-1?sig=1`, true],
    ["https://evidence.example/x", false],
    ["http://localhost:9001/x", false],
    ["/evidence/m-1", false],
    ["not a url", false],
  ])("may send to %s: %s", (url, expected) => {
    expect(isTrustedUploadUrl(url, STORE)).toBe(expected);
  });

  it("never sends plain http to a host that isn't loopback, even when it is the setting", () => {
    expect(isTrustedUploadUrl("http://store.example/x", "http://store.example")).toBe(false);
    expect(isTrustedUploadUrl("https://store.example/x", "https://store.example")).toBe(true);
  });
});

describe("the PUT (A6, S-31, U33)", () => {
  it("sends the hashed bytes with only the ticket's headers, no cookie and no token", async () => {
    const { result, bytes } = put();
    expect(await result).toBe("uploaded");
    const request = FakeRequest.last as FakeRequest;
    expect(request.method).toBe("PUT");
    expect(request.url).toBe(aTicket().url);
    expect(request.withCredentials).toBe(false);
    expect(request.headers).toEqual({ "Content-Type": "application/pdf" });
    expect(request.headers).not.toHaveProperty("Authorization");
    expect(request.body).toBe(bytes);
    expect(request.timeout).toBe(putTimeoutMs(3));
  });

  it("gives the store longer for a bigger file", () => {
    expect(putTimeoutMs(0)).toBe(30_000);
    expect(putTimeoutMs(EVIDENCE_MAX_BYTES)).toBe(
      30_000 + Math.ceil((EVIDENCE_MAX_BYTES / 25_000) * 1_000),
    );
  });

  it("reports progress as a whole percentage, when the browser knows the total", async () => {
    FakeRequest.respond = (request) => {
      request.upload.onprogress?.({
        lengthComputable: false,
        loaded: 1,
        total: 0,
      } as ProgressEvent);
      request.upload.onprogress?.({ lengthComputable: true, loaded: 1, total: 3 } as ProgressEvent);
      request.answer(200);
    };
    const { result, onProgress } = put();
    await result;
    expect(onProgress.mock.calls).toEqual([[33]]);
  });

  it("refuses a URL of another store, sending nothing", async () => {
    const { result } = put(aTicket({ url: "https://elsewhere.example/evidence/m-1" }));
    expect(await result).toBe("refused");
    expect(FakeRequest.last).toBeNull();
  });

  it("asks for a new ticket once its time has passed, sending nothing (A3)", async () => {
    const { result } = put(aTicket({ expiresAt: "2026-12-20T10:00:00Z" }));
    expect(await result).toBe("expired");
    expect(FakeRequest.last).toBeNull();
  });

  it("reads the clock itself when none is given", async () => {
    const bytes = new Uint8Array([1]).buffer;
    const options = {
      signal: new AbortController().signal,
      trustedOrigin: STORE,
      onProgress: vi.fn(),
    };
    const past = aTicket({ expiresAt: new Date(Date.now() - 1_000).toISOString() });
    expect(await putFile(past, bytes, options)).toBe("expired");
  });

  it("sends nothing once the task was cancelled", async () => {
    const cancelled = new AbortController();
    cancelled.abort();
    expect(await put(aTicket(), cancelled.signal).result).toBe("aborted");
    expect(FakeRequest.last).toBeNull();
  });

  it("stops the PUT when the task is cancelled on the way", async () => {
    const task = new AbortController();
    FakeRequest.respond = () => task.abort();
    expect(await put(aTicket(), task.signal).result).toBe("aborted");
  });

  it.each([
    ["the store refused the link (expired)", 403, undefined, "expired"],
    ["another status", 500, undefined, "failed"],
    ["a 204", 204, undefined, "failed"],
    ["a redirect it followed", 200, `${STORE}/elsewhere`, "failed"],
  ])("reads %s", async (_, status, responseURL, expected) => {
    FakeRequest.respond = (request) => request.answer(status, responseURL ?? request.url);
    expect(await put().result).toBe(expected);
  });

  it.each([
    ["a lost connection", (request: FakeRequest) => request.onerror?.()],
    ["a timeout", (request: FakeRequest) => request.ontimeout?.()],
  ])("fails on %s", async (_, end) => {
    FakeRequest.respond = end;
    expect(await put().result).toBe("failed");
  });

  it("takes its listener off the task's signal once it ends", async () => {
    const task = new AbortController();
    const remove = vi.spyOn(task.signal, "removeEventListener");
    await put(aTicket(), task.signal).result;
    expect(remove).toHaveBeenCalledWith("abort", expect.any(Function));
  });
});
