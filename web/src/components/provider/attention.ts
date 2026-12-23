import { isProviderCopyKey, tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { BranchSummary } from "@/lib/provider-api";

// The overview's "Needs your attention" list (ST-053 slice b; design §12 SCR-WP-01, §17.3, §20
// U4; AC-b3, AC-b4), from API-40.6b alone. Each row names its branch, and the overview links it to
// the branch's page (slice c2, §33.2).

const MINUTE_MS = 60_000;
const HOUR_MINUTES = 60;
const DAY_HOURS = 24;
/** §12 N6 (DEC-054): an ended live status is mentioned for a day, then it is just history. */
const RECENT_MS = DAY_HOURS * HOUR_MINUTES * MINUTE_MS;

/** A branch's name in the page's language, with the English one as the fallback. */
export function branchName(branch: Pick<BranchSummary, "name" | "nameKn">, locale: Locale): string {
  return locale === "kn" && branch.nameKn !== null ? branch.nameKn : branch.name;
}

/** "3 hours ago" in the page's language, from the server's time and the page's clock. */
export function timeAgo(timestamp: string, now: Date, locale: Locale): string {
  const minutes = Math.max(0, Math.round((now.getTime() - Date.parse(timestamp)) / MINUTE_MS));
  const format = new Intl.RelativeTimeFormat(`${locale}-IN`, { numeric: "auto" });
  if (minutes < HOUR_MINUTES) return format.format(-minutes, "minute");
  const hours = Math.round(minutes / HOUR_MINUTES);
  if (hours < DAY_HOURS) return format.format(-hours, "hour");
  return format.format(-Math.round(hours / DAY_HOURS), "day");
}

/** A live status's name; a code this page doesn't know is shown as sent, never dropped. */
function statusLabel(status: string, locale: Locale): string {
  const key = `wp.status.${status}`;
  return isProviderCopyKey(key) ? tp(locale, key) : status;
}

/**
 * The rows that need doing for one branch, in a fixed order: not ready to publish, a location
 * waiting for staff, and no opening hours. These are what the heading counts.
 */
export function attentionOf(branch: BranchSummary, locale: Locale): string[] {
  // Its owner can do nothing about a suspended branch but ask (ST-081).
  if (branch.status === "SUSPENDED") return [];
  const name = branchName(branch, locale);
  const rows: string[] = [];
  const count = branch.publishBlockers.length;
  if (count > 0)
    rows.push(tp(locale, "wp.overview.attention.notPublishable", { branch: name, count }));
  if (branch.locationReview !== null) {
    rows.push(tp(locale, "wp.overview.attention.locationWaiting", { branch: name }));
  }
  if (!branch.hasHours) rows.push(tp(locale, "wp.overview.attention.noHours", { branch: name }));
  return rows;
}

/**
 * A live status that ended within the last day, as information the heading doesn't count (U15). It
 * reads "Not recently confirmed", never as the status it was (AC-b4, INV-06).
 */
export function recentlyEndedOf(branch: BranchSummary, now: Date, locale: Locale): string | null {
  const live = branch.liveStatus;
  if (live === null || live.isCurrent) return null;
  if (now.getTime() - Date.parse(live.expiresAt) > RECENT_MS) return null;
  return tp(locale, "wp.overview.attention.statusExpired", {
    branch: branchName(branch, locale),
    status: statusLabel(live.status, locale),
    time: timeAgo(live.expiresAt, now, locale),
  });
}
