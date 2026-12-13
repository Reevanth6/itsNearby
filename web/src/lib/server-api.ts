import { isIP } from "node:net";
import { unstable_cache } from "next/cache";
import { headers } from "next/headers";
import { apiBaseUrl, type Lookup } from "@/lib/api";
import { queryString } from "@/lib/query";
import { timeoutSignal } from "@/lib/timeout";

// Guest reads for the server-rendered profile and category pages (ST-042 design §2 and §6,
// DEC-035).
//
// - One answer per URL for 5 minutes, whoever asks: unstable_cache keyed on the path and query
//   only. A fetch that sets a per-visitor header would be cached per visitor (architect review
//   §11), so the fetch inside is no-store.
// - The visitor's address goes to the API so guest limits apply per visitor, read only from the
//   header the trusted edge sets (WEB_CLIENT_IP_HEADER); without that setting nothing is forwarded
//   (security review S-2). The visitor whose request misses the cache is the one charged.
// - Never a token or a cookie: the server renders the guest variant only, and no contact enters a
//   cache (S-1).

/**
 * DEC-035: a profile may be up to 5 minutes old; live status and open now are worked out in the
 * browser.
 */
export const GUEST_READ_REVALIDATE_SECONDS = 300;

/** A page doesn't wait longer than this for the API: it renders its unavailable state instead. */
const GUEST_READ_TIMEOUT_MS = 5_000;

export type GuestRead = {
  path: string;
  params?: Record<string, string | undefined>;
  /**
   * Tags to invalidate the answer by, e.g. "branch:{id}" for the refresh hook (DEC-035:
   * ST-051/ST-053).
   */
  tags: string[];
  /** True for a single item, whose 404 means "no such item"; a list's 404 is a broken API. */
  isNotFoundAnAnswer: boolean;
};

class UnavailableError extends Error {}

/** A guest GET through the shared 5-minute cache; an unavailable answer is never cached. */
export async function guestRead<T>(read: GuestRead): Promise<Lookup<T>> {
  const url = `${read.path}${queryString(read.params ?? {})}`;
  const forwardedFor = await visitorAddress();
  const cachedRead = unstable_cache(
    () => fetchAsGuest<T>(url, forwardedFor, read.isNotFoundAnAnswer),
    ["guest-read", url],
    { revalidate: GUEST_READ_REVALIDATE_SECONDS, tags: read.tags },
  );
  try {
    return await cachedRead();
  } catch (error) {
    console.warn(
      "Guest read failed",
      read.path,
      error instanceof UnavailableError ? error.message : error,
    );
    return { status: "unavailable" };
  }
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
  isNotFoundAnAnswer: boolean,
): Promise<Lookup<T>> {
  const response = await fetch(`${apiBaseUrl()}${url}`, {
    cache: "no-store",
    headers: forwardedFor === null ? {} : { "X-Forwarded-For": forwardedFor },
    signal: timeoutSignal(GUEST_READ_TIMEOUT_MS),
  });
  if (isNotFoundAnAnswer && response.status === 404) return { status: "notFound" };
  // Thrown, not returned, so unstable_cache keeps no unavailable answer for 5 minutes.
  if (!response.ok) throw new UnavailableError(`status ${response.status}`);
  return { status: "found", value: (await response.json()) as T };
}
