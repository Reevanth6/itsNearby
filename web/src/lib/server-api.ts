import { isIP } from "node:net";
import { unstable_cache } from "next/cache";
import { headers } from "next/headers";
import { apiBaseUrl, type Category, type Lookup } from "@/lib/api";
import { reportFailedRead } from "@/lib/faults/server";
import { queryString } from "@/lib/query";
import { timeoutSignal } from "@/lib/timeout";

// Guest reads for the server-rendered profile and category pages (ST-042 design §2 and §6,
// DEC-041).
//
// - One answer per URL for 5 minutes, whoever asks: unstable_cache keyed on the path and query
//   only. A fetch that sets a per-visitor header would be cached per visitor (architect review
//   §11), so the fetch inside is no-store.
// - Never older than that: unstable_cache answers with an expired entry of any age and refreshes it
//   behind, so an answer carries when it was read, and an old one is read again first (BUG-023).
// - The visitor's address goes to the API so guest limits apply per visitor, read only from the
//   header the trusted edge sets (WEB_CLIENT_IP_HEADER); without that setting nothing is forwarded
//   (security review S-2). The visitor whose request misses the cache is the one charged.
// - Never a token or a cookie: the server renders the guest variant only, and no contact enters a
//   cache (S-1).

/**
 * DEC-041: a profile may be up to 5 minutes old; live status and open now are worked out in the
 * browser.
 */
export const GUEST_READ_REVALIDATE_SECONDS = 300;

/** A page doesn't wait longer than this for the API: it renders its unavailable state instead. */
const GUEST_READ_TIMEOUT_MS = 5_000;

export type GuestRead = {
  path: string;
  params?: Record<string, string | undefined>;
  /**
   * Tags to invalidate the answer by, e.g. "branch:{id}" for the refresh hook (DEC-041:
   * ST-051/ST-053).
   */
  tags: string[];
  /** True for a single item, whose 404 means "no such item"; a list's 404 is a broken API. */
  isNotFoundAnAnswer: boolean;
};

class UnavailableError extends Error {
  constructor(readonly status: number) {
    super(`status ${status}`);
  }
}
/** The API's guest limit (429): the visitor's doing or their network's, not a fault of ours. */
class RateLimitedError extends UnavailableError {}

/**
 * Thrown so that no 404 is kept: Next's file cache never evicts, and each made-up id would be a new
 * file in it (ST-066 security review S-7).
 */
class NotFoundError extends Error {}

type TimedAnswer<T> = { answer: Lookup<T>; readAt: number };

/** An answer with when it was asked for, so its age never leaves out the time it took. */
async function timed<T>(reading: Promise<Lookup<T>>): Promise<TimedAnswer<T>> {
  const readAt = Date.now();
  return { answer: await reading, readAt };
}

const RATE_LIMITED_LOG_MS = 60_000;
let rateLimited = { count: 0, loggedAt: Number.NEGATIVE_INFINITY };

/** One line a minute with how many, so a visitor over the limit can't bury real faults (S-13). */
function countRateLimited() {
  rateLimited.count += 1;
  const now = Date.now();
  if (now - rateLimited.loggedAt < RATE_LIMITED_LOG_MS) return;
  console.warn("Guest reads over the API's limit", rateLimited.count);
  rateLimited = { count: 0, loggedAt: now };
}

const isExpired = ({ readAt }: TimedAnswer<unknown>) =>
  Date.now() - readAt >= GUEST_READ_REVALIDATE_SECONDS * 1000;

/** A guest GET through the shared 5-minute cache; an unavailable answer is never cached. */
export async function guestRead<T>(read: GuestRead): Promise<Lookup<T>> {
  const url = `${read.path}${queryString(read.params ?? {})}`;
  // "2": an entry stored before BUG-023's fix holds no time, so its key is left behind.
  return readThroughCache(["guest-read-2", url], read, (forwardedFor) =>
    fetchAsGuest<T>(url, forwardedFor, read),
  );
}

/**
 * The first pages of a list, at most `maxPages`, each asked for with the cursor of the one before
 * (ST-119 slice 6). They are one entry of the same cache, under the address of the first: a cursor
 * is new with every answer, and as a key each would be an entry Next never evicts (ST-066 S-7).
 * All of them share the time of one read, so a visitor waits no longer for a further page than for
 * the first; one that fails, or is out of time, makes the whole answer unavailable, which isn't kept.
 */
export async function guestReadPages(
  read: GuestRead,
  nextCursorOf: (page: unknown) => string | null,
  maxPages: number,
): Promise<Lookup<unknown[]>> {
  const urlOf = (cursor: string | null) =>
    `${read.path}${queryString({ ...read.params, cursor: cursor ?? undefined })}`;
  return readThroughCache(
    ["guest-read-pages", String(maxPages), urlOf(null)],
    read,
    async (forwardedFor) => {
      const signal = timeoutSignal(GUEST_READ_TIMEOUT_MS);
      const pages: unknown[] = [];
      let cursor: string | null = null;
      do {
        const page = await fetchAsGuest<unknown>(urlOf(cursor), forwardedFor, { ...read, signal });
        pages.push(page.value);
        cursor = nextCursorOf(page.value);
      } while (cursor !== null && pages.length < maxPages);
      return { status: "found", value: pages };
    },
  );
}

/** `readAsGuest`'s answer from the shared cache, or read now when it is missing or too old. */
async function readThroughCache<T>(
  key: string[],
  read: GuestRead,
  readAsGuest: (forwardedFor: string | null) => Promise<Lookup<T>>,
): Promise<Lookup<T>> {
  const forwardedFor = await visitorAddress();
  // One read an attempt: the page waits for the same one that refreshes the cache behind it.
  let reading: Promise<TimedAnswer<T>> | undefined;
  const readOnce = () => (reading ??= timed(readAsGuest(forwardedFor)));
  const cachedRead = unstable_cache(readOnce, key, {
    revalidate: GUEST_READ_REVALIDATE_SECONDS,
    tags: read.tags,
  });
  try {
    const cached = await cachedRead();
    return (isExpired(cached) ? await readOnce() : cached).answer;
  } catch (error) {
    return failedRead(read.path, error);
  }
}

/** What a guest read that threw answers the page with, leaving a trace of a real fault. */
function failedRead(path: string, error: unknown): Lookup<never> {
  if (error instanceof NotFoundError) return { status: "notFound" };
  if (error instanceof RateLimitedError) {
    countRateLimited();
    return { status: "unavailable" };
  }
  console.warn(
    "Guest read failed",
    path,
    error instanceof UnavailableError ? error.message : error,
  );
  reportFailedRead(path, error instanceof UnavailableError ? error.status : 0);
  return { status: "unavailable" };
}

/**
 * A guest GET that is kept nowhere, for a read that carries the visitor's own words. Each text
 * typed would be a new entry in a cache Next never evicts (security scan 2026-12-26; the reason
 * no 404 is kept either, ST-066 S-7). The visitor's address goes with it, as with every guest
 * read, so the API's limit is theirs and not one the whole site shares.
 */
export async function guestReadUncached<T>(read: Omit<GuestRead, "tags">): Promise<Lookup<T>> {
  const url = `${read.path}${queryString(read.params ?? {})}`;
  try {
    return await fetchAsGuest<T>(url, await visitorAddress(), read);
  } catch (error) {
    return failedRead(read.path, error);
  }
}

/**
 * API-20.6: the categories matching a visitor's words, within `cluster` when there is one. The
 * words are the visitor's, so the answer is never cached.
 */
export async function searchCategories(
  lang: string,
  q: string,
  cluster: string | undefined,
): Promise<Lookup<Category[]>> {
  const found = await guestReadUncached<{ items: Category[] }>({
    path: "/v1/categories",
    params: { lang, q, cluster },
    isNotFoundAnAnswer: false,
  });
  return found.status === "found" ? { status: "found", value: found.value.items } : found;
}

/**
 * The visitor's address from the configured edge header, if it holds one address; else null (S-2).
 */
export async function visitorAddress(): Promise<string | null> {
  const headerName = process.env.WEB_CLIENT_IP_HEADER?.trim();
  if (!headerName) return null;
  const value = (await headers()).get(headerName)?.trim() ?? "";
  return isIP(value) === 0 ? null : value;
}

async function fetchAsGuest<T>(
  url: string,
  forwardedFor: string | null,
  { isNotFoundAnAnswer, signal }: { isNotFoundAnAnswer: boolean; signal?: AbortSignal },
): Promise<{ status: "found"; value: T }> {
  const response = await fetch(`${apiBaseUrl()}${url}`, {
    cache: "no-store",
    headers: forwardedFor === null ? {} : { "X-Forwarded-For": forwardedFor },
    signal: signal ?? timeoutSignal(GUEST_READ_TIMEOUT_MS),
  });
  if (isNotFoundAnAnswer && response.status === 404) throw new NotFoundError();
  // Thrown, not returned, so unstable_cache keeps no unavailable answer for 5 minutes.
  if (response.status === 429) throw new RateLimitedError(429);
  if (!response.ok) throw new UnavailableError(response.status);
  return { status: "found", value: (await response.json()) as T };
}
