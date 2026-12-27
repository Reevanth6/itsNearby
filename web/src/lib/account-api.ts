import { ApiError, getWithSession, sendWithSession } from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { randomId } from "@/lib/random-id";
import { isObject, isText, isTextOrNull } from "@/lib/shape";

// "Your data" (ST-115, API-10.10): the person's own file, and closing their account. Every call
// throws the ApiError it got; the page says what each means.

export type RequestKind = "DATA_EXPORT" | "ACCOUNT_DELETION";

/** One of the person's own requests; the file's id and last day only while it can be downloaded. */
export type AccountRequest = {
  kind: string;
  status: string;
  requestedAt: string;
  fileId: string | null;
  readyUntil: string | null;
};

/** What closing the account does to a business (`ClosureOutcomes`). */
export const CLOSURE_OUTCOMES = [
  "STAYS_UNMANAGED",
  "STAYS_WITH_CO_OWNER",
  "STAYS_SUSPENDED",
  "REMOVED",
] as const;
export type ClosureOutcome = (typeof CLOSURE_OUTCOMES)[number];

export type ClosingBusiness = {
  id: string;
  name: string;
  outcome: ClosureOutcome;
  /** False for one run from home, whose name and area stay (DEC-089 item 3). */
  hasPublicPlace: boolean;
};

const REQUESTS = "/v1/me/deletion-requests";
const FILE_NAME = "stepnear-your-data.json";
/** A slow phone may take a while over a big file; other calls give up after 15 s. */
const DOWNLOAD_TIMEOUT_MS = 120_000;
/** How long the browser may take to start on the file before its address is taken back (S-9). */
const ADDRESS_KEPT_MS = 10_000;

/** GET /v1/me/deletion-requests, newest first. */
export async function accountRequests(): Promise<AccountRequest[]> {
  return itemsOf(await (await getWithSession(REQUESTS)).json(), "items", isAccountRequest);
}

/** GET /v1/me/account-closure: read again before the person is asked, as a co-owner may leave. */
export async function closingBusinesses(): Promise<ClosingBusiness[]> {
  const response = await getWithSession("/v1/me/account-closure");
  return itemsOf(await response.json(), "businesses", isClosingBusiness);
}

/** What the list may show from before: an old file, or the request that this one repeats. */
type AskedBefore = { oldFileId?: string; isRepeat?: boolean };

/**
 * POST /v1/me/deletion-requests with a code's token. When the answer is lost on the way, the list
 * says whether the request arrived; for a deletion, so does an account that is no longer there. Of
 * a repeat the list says nothing: the request was in it already.
 */
export async function askFor(
  kind: RequestKind,
  stepUpToken: string,
  { oldFileId, isRepeat = false }: AskedBefore = {},
): Promise<void> {
  try {
    await sendWithSession(
      REQUESTS,
      "POST",
      { kind },
      { "Idempotency-Key": randomId(), "X-Step-Up-Token": stepUpToken },
    );
  } catch (error) {
    if (!isLost(error) || isRepeat || !(await hasArrived(kind, oldFileId))) throw error;
  }
}

/** The person's file, saved by the browser under our name; 403 `step_up_required`: a code first. */
export async function downloadFile(fileId: string, stepUpToken?: string): Promise<void> {
  const response = await getWithSession(
    `/v1/me/data-exports/${encodeURIComponent(fileId)}`,
    undefined,
    {
      headers: stepUpToken === undefined ? {} : { "X-Step-Up-Token": stepUpToken },
      timeoutMs: DOWNLOAD_TIMEOUT_MS,
    },
  );
  const address = URL.createObjectURL(await response.blob());
  const link = document.createElement("a");
  link.href = address;
  link.download = FILE_NAME;
  link.click();
  setTimeout(() => URL.revokeObjectURL(address), ADDRESS_KEPT_MS);
}

async function hasArrived(kind: RequestKind, oldFileId?: string): Promise<boolean> {
  try {
    const requests = await accountRequests();
    return requests.some(
      ({ kind: asked, status, fileId }) =>
        asked === kind && (status === "REQUESTED" || (fileId !== null && fileId !== oldFileId)),
    );
  } catch (error) {
    // This session had a code accepted a moment ago; that it is gone means that the account is. The
    // API says no more, so one that was signed out elsewhere in that moment reads the same (§2).
    return kind === "ACCOUNT_DELETION" && error instanceof ApiError && error.status === 401;
  }
}

const isLost = (error: unknown) => error instanceof ApiError && error.status === 0;

function itemsOf<T>(body: unknown, list: string, isItem: (value: unknown) => value is T): T[] {
  const items = isObject(body) ? body[list] : undefined;
  if (Array.isArray(items) && items.every(isItem)) return items;
  reportUnreadable("sign-in");
  throw new ApiError(200, "unreadable", null);
}

function isAccountRequest(value: unknown): value is AccountRequest {
  return (
    isObject(value) &&
    isText(value.kind) &&
    isText(value.status) &&
    isText(value.requestedAt) &&
    isTextOrNull(value.fileId) &&
    isTextOrNull(value.readyUntil)
  );
}

function isClosingBusiness(value: unknown): value is ClosingBusiness {
  return (
    isObject(value) &&
    isText(value.id) &&
    isText(value.name) &&
    CLOSURE_OUTCOMES.some((outcome) => outcome === value.outcome) &&
    typeof value.hasPublicPlace === "boolean"
  );
}
