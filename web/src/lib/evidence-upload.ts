import { type CallGuard, getWithSession, sendWithSession } from "@/lib/auth";
import { attempt, type ClaimsOutcome, shaped } from "@/lib/claims-api";
import { isLoopback, uploadOriginOf } from "@/lib/security-headers";

// A claim's evidence file on its way to the store (ST-053 slice f; design §27.1, §27.3, §28.1 A3,
// A5, A6, A8; security S-31, S-34, S-35; §30 item 2, §30.1 items 3 and 5): API-60.1 asks for a
// presigned PUT, the browser sends the file straight to the store, API-60.2 says it arrived with
// its SHA-256, and API-60.3 says whether the scan let it through.

/** API-60.1's limit for evidence (design §6); checked here first so nothing is asked for (S-35). */
export const EVIDENCE_MAX_BYTES = 10 * 1024 * 1024;

const DOCUMENT_TYPES = ["application/pdf", "image/jpeg", "image/png"] as const;
const PHOTO_TYPES = ["image/jpeg", "image/png"] as const;
const STOREFRONT_PHOTO = "STOREFRONT_PHOTO";
/** ST-120 (DEC-106): their tools, or them at work, from someone who works from home. */
export const WORK_PHOTO = "WORK_PHOTO";

/** True for a kind of evidence that is a photo; the others are documents, PDFs too. */
export function isPhotoKind(evidenceType: string): boolean {
  return evidenceType === STOREFRONT_PHOTO || evidenceType === WORK_PHOTO;
}

/** What the file input offers for each kind (U33's `accept`). */
export function acceptedTypes(evidenceType: string): readonly string[] {
  return isPhotoKind(evidenceType) ? PHOTO_TYPES : DOCUMENT_TYPES;
}

/** Why a picked file can't be sent, before anything is asked of the API (S-35). */
export function fileProblem(file: File, evidenceType: string): "too-big" | "wrong-type" | null {
  if (!acceptedTypes(evidenceType).includes(file.type)) return "wrong-type";
  return file.size > EVIDENCE_MAX_BYTES || file.size === 0 ? "too-big" : null;
}

/** API-60.1's answer: where to PUT, with which headers, until when. Never logged or shown. */
export type UploadTicket = {
  mediaId: string;
  url: string;
  method: string;
  headers: Record<string, string>;
  expiresAt: string;
};

/** API-60.3, as far as the claim page reads it (A8). */
export type MediaState = { id: string; processingStatus: string; blockReason: string | null };

export type NewUpload = {
  businessId: string;
  mimeType: string;
  sizeBytes: number;
  /** The box the person ticked beside the privacy notice (S-32); never set for them. */
  rightsAttestation: true;
};

/** API-60.1, one key per attempt of a file: a retry after a lost answer gets the same ticket. */
export function createUpload(
  upload: NewUpload,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<ClaimsOutcome<UploadTicket>> {
  return attempt(async () => {
    const body = { purpose: "CLAIM_EVIDENCE", ...upload };
    const headers = { "Idempotency-Key": idempotencyKey };
    const response = await sendWithSession("/v1/media/uploads", "POST", body, headers, guard);
    return ticketOf(shaped(await response.json(), isCreatedUpload));
  });
}

/** API-60.2: the file is in the store; the scan starts. */
export function completeUpload(
  mediaId: string,
  sha256: string,
  guard: CallGuard,
): Promise<ClaimsOutcome<MediaState>> {
  return attempt(async () => {
    const path = `${mediaPath(mediaId)}/complete`;
    const body = { sha256, requestAi: false };
    const response = await sendWithSession(path, "POST", body, undefined, guard);
    return stateOf(shaped(await response.json(), isMediaState));
  });
}

/** API-60.3: where the scan is. */
export function readMedia(mediaId: string, guard: CallGuard): Promise<ClaimsOutcome<MediaState>> {
  return attempt(async () => {
    const response = await getWithSession(mediaPath(mediaId), guard);
    return stateOf(shaped(await response.json(), isMediaState));
  });
}

/** The file's SHA-256 as 64 hex digits, from the very bytes that will be sent (S-31). */
export async function sha256Hex(bytes: ArrayBuffer): Promise<string> {
  const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
  return Array.from(digest, (byte) => byte.toString(16).padStart(2, "0")).join("");
}

/** The store's origin this build trusts (S-31), fixed at build as the CSP is. */
export function configuredUploadOrigin(): string {
  return uploadOriginOf({ uploadOrigin: process.env.NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN });
}

/** Whether a ticket's URL may be sent to: absolute, the trusted origin, https unless loopback. */
export function isTrustedUploadUrl(url: string, trustedOrigin: string): boolean {
  let parsed: URL;
  try {
    parsed = new URL(url);
  } catch {
    return false;
  }
  const isSecure =
    parsed.protocol === "https:" || (parsed.protocol === "http:" && isLoopback(parsed));
  return isSecure && parsed.origin === trustedOrigin;
}

/**
 * How a PUT ended. `expired`: the ticket's time passed or the store said 403, so the next try
 * asks for a new ticket with a new key (A3). `refused`: the URL isn't the trusted store's.
 */
export type PutResult = "uploaded" | "expired" | "failed" | "aborted" | "refused";

export type PutOptions = {
  signal: AbortSignal;
  trustedOrigin: string;
  onProgress: (percent: number) => void;
  now?: () => number;
};

// A slow phone network: 30 s to start, then 25 kB a second (10 MB in under 7 minutes).
const PUT_BASE_TIMEOUT_MS = 30_000;
const PUT_BYTES_PER_SECOND = 25_000;

export function putTimeoutMs(sizeBytes: number): number {
  return PUT_BASE_TIMEOUT_MS + Math.ceil((sizeBytes / PUT_BYTES_PER_SECOND) * 1_000);
}

/**
 * The PUT, by XMLHttpRequest for its progress (U33): no cookie, no token (A6, S-31), only the
 * ticket's headers, and the bytes that were hashed. XHR can't refuse a redirect, so the CSP's
 * `connect-src` stops a hop elsewhere and a `responseURL` other than the one sent is a failure.
 */
export function putFile(
  ticket: UploadTicket,
  bytes: ArrayBuffer,
  options: PutOptions,
): Promise<PutResult> {
  if (!isTrustedUploadUrl(ticket.url, options.trustedOrigin)) return Promise.resolve("refused");
  const now = options.now ?? Date.now;
  if (Date.parse(ticket.expiresAt) <= now()) return Promise.resolve("expired");
  if (options.signal.aborted) return Promise.resolve("aborted");
  return new Promise((resolve) => {
    const request = new XMLHttpRequest();
    const sent = new URL(ticket.url).href;
    request.open(ticket.method, ticket.url);
    request.withCredentials = false;
    request.timeout = putTimeoutMs(bytes.byteLength);
    for (const [name, value] of Object.entries(ticket.headers))
      request.setRequestHeader(name, value);
    request.upload.onprogress = (event) => {
      if (event.lengthComputable)
        options.onProgress(Math.floor((event.loaded * 100) / event.total));
    };
    const stop = () => request.abort();
    options.signal.addEventListener("abort", stop, { once: true });
    const settle = (result: PutResult) => {
      options.signal.removeEventListener("abort", stop);
      resolve(result);
    };
    request.onload = () => settle(loadedResult(request, sent));
    request.onerror = () => settle("failed");
    request.ontimeout = () => settle("failed");
    request.onabort = () => settle("aborted");
    request.send(bytes);
  });
}

const STORE_REFUSED = 403;
const STORE_OK = 200;

function loadedResult(request: XMLHttpRequest, sent: string): PutResult {
  if (request.responseURL !== sent) return "failed";
  if (request.status === STORE_REFUSED) return "expired";
  return request.status === STORE_OK ? "uploaded" : "failed";
}

function mediaPath(mediaId: string): string {
  return `/v1/media/${encodeURIComponent(mediaId)}`;
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isTextRecord(value: unknown): value is Record<string, string> {
  return isObject(value) && Object.values(value).every((item) => typeof item === "string");
}

type CreatedUpload = {
  mediaId: string;
  upload: { url: string; method: string; headers: Record<string, string>; expiresAt: string };
};

function isCreatedUpload(value: unknown): value is CreatedUpload {
  if (!isObject(value) || typeof value.mediaId !== "string" || !isObject(value.upload))
    return false;
  const { url, method, headers, expiresAt } = value.upload;
  return (
    typeof url === "string" &&
    method === "PUT" &&
    isTextRecord(headers) &&
    typeof expiresAt === "string"
  );
}

function ticketOf({ mediaId, upload }: CreatedUpload): UploadTicket {
  const { url, method, headers, expiresAt } = upload;
  return { mediaId, url, method, headers, expiresAt };
}

function isMediaState(value: unknown): value is MediaState {
  return (
    isObject(value) &&
    typeof value.id === "string" &&
    typeof value.processingStatus === "string" &&
    (value.blockReason === null || typeof value.blockReason === "string")
  );
}

function stateOf({ id, processingStatus, blockReason }: MediaState): MediaState {
  return { id, processingStatus, blockReason };
}
