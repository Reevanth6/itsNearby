"use client";

import { momentDay, momentTime } from "@/lib/hours-text";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import type { PublicBranch } from "@/lib/profile-api";
import { liveStatusNow, openStateNow } from "@/lib/profile-state";
import { useNow } from "./use-now";

type OpenNowLineProps = {
  locale: Locale;
  /**
   * Only what the line shows: no location or contact reaches the browser through it (UX-WEB-04).
   */
  branch: Pick<PublicBranch, "hours" | "liveStatus">;
  isBusinessClosed: boolean;
};

/**
 * Open now with the next change, and the live status, worked out in the browser so a cached answer
 * never shows a stale state (DEC-035, 01 §4.6-4.7). Text, never colour alone (UX-DS-01); empty
 * until mounted, keeping its height.
 */
export function OpenNowLine({ locale, branch, isBusinessClosed }: OpenNowLineProps) {
  const now = useNow();

  return (
    <div className="open-now" aria-live="polite">
      {now !== null && (
        <>
          <p>{openText(locale, branch, isBusinessClosed, now)}</p>
          <LiveStatus locale={locale} branch={branch} now={now} />
        </>
      )}
    </div>
  );
}

function openText(
  locale: Locale,
  branch: Pick<PublicBranch, "hours">,
  isBusinessClosed: boolean,
  now: Date,
): string {
  const state = openStateNow(branch, now, isBusinessClosed);
  if (state.openNow === null) return t(locale, "hours.notProvided");
  const status = t(locale, state.openNow ? "hours.openNow" : "hours.closedNow");
  if (state.nextChange === null) return status;
  const time = momentTime(locale, state.nextChange.at);
  const next = state.openNow
    ? format(t(locale, "hours.closesAt"), { time })
    : opensText(locale, state.nextChange.at, now, time);
  return `${status} · ${next}`;
}

function opensText(locale: Locale, at: Date, now: Date, time: string): string {
  const isToday =
    momentDay(locale, at) === momentDay(locale, now) && at.getTime() - now.getTime() < 86_400_000;
  return isToday
    ? format(t(locale, "hours.opensToday"), { time })
    : format(t(locale, "hours.opensAt"), { day: momentDay(locale, at), time });
}

function LiveStatus({
  locale,
  branch,
  now,
}: {
  locale: Locale;
  branch: Pick<PublicBranch, "liveStatus">;
  now: Date;
}) {
  const live = liveStatusNow(branch, now);
  if (live === null) return null;
  // An expired status is never shown as the status it was (PROV-06.1).
  const key: CopyKey =
    live.kind === "current" ? `live.${live.status}` : "trust.notRecentlyConfirmed";
  return <p>{t(locale, key)}</p>;
}
