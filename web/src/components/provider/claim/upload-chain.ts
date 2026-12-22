import { attachEvidence, type ClaimsOutcome } from "@/lib/claims-api";
import {
  completeUpload,
  configuredUploadOrigin,
  createUpload,
  fileProblem,
  putFile,
  readMedia,
  sha256Hex,
  type MediaState,
  type UploadTicket,
} from "@/lib/evidence-upload";
import { randomId } from "@/lib/random-id";

// One evidence file from the person's pick to the claim (ST-053 slice f; design §27.3, §28.1 A3,
// A4, A8; security S-31, S-34 to S-36; §30 item 2, §30.1 items 3 and 5). Every step runs under the
// task's guard: once it aborts, or someone else is signed in, nothing more is sent.

/** What the row shows while the file is on its way (U33). */
export type UploadStage = "preparing" | "uploading" | "checking";

/** Why a file didn't reach the claim, each with its own line (§28.5). */
export type UploadProblem =
  | "tooBig"
  | "wrongType"
  | "wrongTypePhoto"
  | "dailyLimit"
  | "blocked"
  | "connectionLost"
  | "failed";

export type UploadEnd =
  | { kind: "added" }
  | { kind: "still-checking"; mediaId: string }
  /** `mayBeAttached`: only the attach had no answer, so the file may be on the claim (S-7). */
  | { kind: "problem"; problem: UploadProblem; mayBeAttached?: true }
  /** The claim changed under the upload (another tab, a decision): read it again (§27.3). */
  | { kind: "claim-changed" }
  | { kind: "signed-out" }
  | { kind: "aborted"; mayBeAttached?: true };

export type UploadRequest = {
  claimId: string;
  businessId: string;
  evidenceType: string;
  file: File;
  /** A GSTIN, only with a GST certificate. */
  reference: string | null;
  /**
   * API-60.1's Idempotency-Key, made once per picked file: a Try again after a lost answer gets the
   * same ticket back instead of spending another of the day's uploads (security S-51, §27.3).
   */
  ticketKey: string;
};

export type ChainContext = {
  signal: AbortSignal;
  userId: string;
  onStage: (stage: UploadStage, percent: number) => void;
  /** Waits that long, or less if the task aborts. Tests pass their own. */
  wait?: (milliseconds: number, signal: AbortSignal) => Promise<void>;
};

/** A8: 1 s, 2 s, 4 s, then every 5 s, 2 minutes at most; then "Still checking" and a Refresh. */
export const POLL_DELAYS_MS = [1_000, 2_000, 4_000] as const;
export const POLL_EVERY_MS = 5_000;
export const POLL_LIMIT_MS = 120_000;

const STOREFRONT_PHOTO = "STOREFRONT_PHOTO";

/** The whole chain for a picked file. */
export async function uploadEvidence(
  request: UploadRequest,
  context: ChainContext,
): Promise<UploadEnd> {
  const problem = fileProblem(request.file, request.evidenceType);
  if (problem !== null)
    return { kind: "problem", problem: pickedProblem(problem, request.evidenceType) };
  context.onStage("preparing", 0);
  let bytes: ArrayBuffer | null = await request.file.arrayBuffer();
  const sha256 = await sha256Hex(bytes);
  if (context.signal.aborted) return { kind: "aborted" };
  const sent = await sendBytes(request, bytes, context);
  // S-34: the bytes aren't kept once they are in the store, or couldn't be sent.
  bytes = null;
  if ("kind" in sent) return sent;
  return checkAndAttach(request, sent.mediaId, sha256, context);
}

/** "Refresh" after the poll's cap: the file is in the store; check again, then attach. */
export async function resumeEvidence(
  request: Omit<UploadRequest, "file">,
  mediaId: string,
  context: ChainContext,
): Promise<UploadEnd> {
  context.onStage("checking", 100);
  return attachWhenReady(request, mediaId, context);
}

function pickedProblem(problem: "too-big" | "wrong-type", evidenceType: string): UploadProblem {
  if (problem === "too-big") return "tooBig";
  return evidenceType === STOREFRONT_PHOTO ? "wrongTypePhoto" : "wrongType";
}

/**
 * A3: the file's key for its first ticket; a link that expired before or during the PUT is asked
 * for once more, with a new key, since the same key would give the same expired link back.
 */
async function sendBytes(
  request: UploadRequest,
  bytes: ArrayBuffer,
  context: ChainContext,
): Promise<{ mediaId: string } | UploadEnd> {
  for (let attempt = 0; attempt < 2; attempt += 1) {
    const key = attempt === 0 ? request.ticketKey : randomId();
    const ticket = await askForTicket(request, key, context);
    if ("kind" in ticket) return ticket;
    context.onStage("uploading", 0);
    const result = await putFile(ticket, bytes, {
      signal: context.signal,
      trustedOrigin: configuredUploadOrigin(),
      onProgress: (percent) => context.onStage("uploading", percent),
    });
    if (result === "uploaded") return { mediaId: ticket.mediaId };
    if (result !== "expired") return putEnd(result);
  }
  return { kind: "problem", problem: "failed" };
}

function putEnd(result: "failed" | "aborted" | "refused"): UploadEnd {
  if (result === "aborted") return { kind: "aborted" };
  // S-31: a URL of another store is never sent to, nor written anywhere.
  if (result === "refused") console.warn("Upload refused: the store isn't the trusted one");
  return { kind: "problem", problem: result === "failed" ? "connectionLost" : "failed" };
}

async function askForTicket(
  request: UploadRequest,
  key: string,
  context: ChainContext,
): Promise<UploadTicket | UploadEnd> {
  const upload = {
    businessId: request.businessId,
    mimeType: request.file.type,
    sizeBytes: request.file.size,
    rightsAttestation: true as const,
  };
  const ticket = await createUpload(upload, key, guardOf(context));
  if (ticket.status === "found") return ticket.value;
  switch (ticket.status) {
    case "rate-limited":
      return { kind: "problem", problem: "dailyLimit" };
    case "too-large":
      return { kind: "problem", problem: "tooBig" };
    case "wrong-type":
      return { kind: "problem", problem: pickedProblem("wrong-type", request.evidenceType) };
    default:
      return otherEnd(ticket, context);
  }
}

async function checkAndAttach(
  request: Omit<UploadRequest, "file">,
  mediaId: string,
  sha256: string,
  context: ChainContext,
): Promise<UploadEnd> {
  context.onStage("checking", 100);
  const completed = await completeUpload(mediaId, sha256, guardOf(context));
  if (completed.status !== "found") return otherEnd(completed, context);
  const end = scanEnd(completed.value);
  if (end === "ready") return attach(request, mediaId, context);
  return end ?? attachWhenReady(request, mediaId, context);
}

/** A8's end states: READY goes on; BLOCKED and FAILED stop; UPLOADED waits (null). */
function scanEnd(state: MediaState): "ready" | UploadEnd | null {
  switch (state.processingStatus) {
    case "READY":
      return "ready";
    case "BLOCKED":
      // U33: never "virus"; the reason stays with the team.
      return { kind: "problem", problem: "blocked" };
    case "FAILED":
      return { kind: "problem", problem: "failed" };
    default:
      return null;
  }
}

async function attachWhenReady(
  request: Omit<UploadRequest, "file">,
  mediaId: string,
  context: ChainContext,
): Promise<UploadEnd> {
  const wait = context.wait ?? abortableWait;
  let waitedMs = 0;
  for (let round = 0; waitedMs < POLL_LIMIT_MS; round += 1) {
    const delay = POLL_DELAYS_MS[round] ?? POLL_EVERY_MS;
    await wait(delay, context.signal);
    waitedMs += delay;
    if (context.signal.aborted) return { kind: "aborted" };
    const read = await readMedia(mediaId, guardOf(context));
    // A purged asset (404) can't come back; a lost answer is tried again at the next round.
    if (read.status === "not-found") return { kind: "problem", problem: "failed" };
    if (read.status === "signed-out") return { kind: "signed-out" };
    if (read.status !== "found") continue;
    const end = scanEnd(read.value);
    if (end === "ready") return attach(request, mediaId, context);
    if (end !== null) return end;
  }
  return { kind: "still-checking", mediaId };
}

async function attach(
  request: Omit<UploadRequest, "file">,
  mediaId: string,
  context: ChainContext,
): Promise<UploadEnd> {
  const evidence = {
    evidenceType: request.evidenceType,
    mediaAssetId: mediaId,
    reference: request.reference,
  };
  const attached = await attachEvidence(request.claimId, evidence, guardOf(context));
  if (attached.status === "found") return { kind: "added" };
  // §27.3, §28.1: a 409 (same file, or 5 already) or a 422 (the claim moved on) means the claim
  // isn't what the page shows: it is read again, and says what it now holds.
  if (attached.status === "refused" || attached.status === "not-found")
    return { kind: "claim-changed" };
  const end = otherEnd(attached, context);
  // S-7: a cancel or a lost answer may have come after the file joined the claim.
  if (end.kind === "aborted") return { ...end, mayBeAttached: true };
  const isLost = attached.status === "offline" || attached.status === "unavailable";
  return end.kind === "problem" && isLost ? { ...end, mayBeAttached: true } : end;
}

function otherEnd(
  outcome: Exclude<ClaimsOutcome<unknown>, { status: "found" }>,
  context: ChainContext,
): UploadEnd {
  if (context.signal.aborted) return { kind: "aborted" };
  if (outcome.status === "signed-out") return { kind: "signed-out" };
  return { kind: "problem", problem: outcome.status === "offline" ? "connectionLost" : "failed" };
}

function guardOf(context: ChainContext) {
  return { signal: context.signal, userId: context.userId };
}

function abortableWait(milliseconds: number, signal: AbortSignal): Promise<void> {
  return new Promise((resolve) => {
    const timer = setTimeout(done, milliseconds);
    signal.addEventListener("abort", done, { once: true });
    function done() {
      clearTimeout(timer);
      signal.removeEventListener("abort", done);
      resolve();
    }
  });
}
