import type { PublicBranch } from "@/lib/profile-api";

// DEC-036 (provisional, UX-WEB-03): a permanently closed branch stays indexable with its banner,
// then is noindex once its last update is older than WEB_CLOSED_NOINDEX_DAYS (90 by default), until
// the tables record a closure date.

export const DEFAULT_CLOSED_NOINDEX_DAYS = 90;
const DAY_MS = 86_400_000;

export function closedNoindexDays(): number {
  const configured = Number.parseInt(process.env.WEB_CLOSED_NOINDEX_DAYS ?? "", 10);
  return Number.isInteger(configured) && configured >= 0 ? configured : DEFAULT_CLOSED_NOINDEX_DAYS;
}

export function isProfileIndexable(
  branch: Pick<PublicBranch, "operationalStatus" | "lastUpdatedAt">,
  now: Date,
): boolean {
  if (branch.operationalStatus !== "PERMANENTLY_CLOSED") return true;
  return now.getTime() - Date.parse(branch.lastUpdatedAt) <= closedNoindexDays() * DAY_MS;
}
