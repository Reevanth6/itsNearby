import { openStateAt, type OpenState } from "@/lib/opening-hours";
import type { PublicBranch } from "@/lib/profile-api";

// What the profile shows "now" from an answer up to 5 minutes old (DEC-041, design §2), in the
// browser.

/**
 * Open now at `now`. Until the answer's next change the API's own state holds (nothing flips before
 * it), which also covers what the answer leaves out: special hours that ended yesterday, whose
 * night-before rule the API applied. After it, the browser's port works it out from the hours (01
 * §4.6).
 */
export function openStateNow(
  branch: Pick<PublicBranch, "hours">,
  now: Date,
  isBusinessClosed: boolean,
): OpenState {
  const { hours } = branch;
  if (hours.openNow === null || hours.nextChange === null) {
    return { openNow: hours.openNow, nextChange: null };
  }
  const at = new Date(hours.nextChange.at);
  if (now < at)
    return {
      openNow: hours.openNow,
      nextChange: { at, isOpenAfter: hours.nextChange.isOpenAfter },
    };

  return openStateAt(hours.regular, hours.special, now, isBusinessClosed);
}

/**
 * The live status to show at `now`: the provider's status while it hasn't expired, "expired" after
 * (shown as not recently confirmed, never as Available: PROV-06.1), none when the answer has none
 * (unmanaged, closed, never set).
 */
export function liveStatusNow(
  branch: Pick<PublicBranch, "liveStatus">,
  now: Date,
):
  | { kind: "current"; status: NonNullable<PublicBranch["liveStatus"]>["status"]; setAt: string }
  | { kind: "expired" }
  | null {
  const live = branch.liveStatus;
  if (!live) return null;
  return now.getTime() < Date.parse(live.expiresAt)
    ? { kind: "current", status: live.status, setAt: live.setAt }
    : { kind: "expired" };
}
