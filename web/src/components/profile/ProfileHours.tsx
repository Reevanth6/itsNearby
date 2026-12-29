import { Fragment } from "react";
import {
  dayRunsOf,
  decidingRows,
  intervalText,
  ISO_WEEK,
  specialDatesText,
  weekOf,
  type DayRun,
} from "@/lib/hours-text";
import { t, type CopyKey, type Locale } from "@/lib/i18n";
import type { PublicBranch } from "@/lib/profile-api";
import { WeekHours } from "./WeekHours";

type ProfileHoursProps = { locale: Locale; hours: PublicBranch["hours"] };

/** The hours shown apart from the week's (01 §4.6), in their order on the page. */
const OTHER_HOURS: readonly { scheduleKind: string; title: CopyKey }[] = [
  { scheduleKind: "SERVICE", title: "hours.service" },
  { scheduleKind: "EMERGENCY", title: "hours.emergency" },
];

/**
 * The week's hours and the coming holidays and special hours (SCR-MC-07, 01 §4.6): their words are
 * made on the server, as they don't change within the 5-minute cache. Which day is today is the
 * browser's to say (WeekHours), as is open now (OpenNowLine).
 */
export function ProfileHours({ locale, hours }: ProfileHoursProps) {
  const rows = decidingRows(hours.regular);
  const others = OTHER_HOURS.map(({ scheduleKind, title }) => ({
    title,
    rows: hours.regular.filter((row) => row.scheduleKind === scheduleKind && !rows.includes(row)),
  })).filter((other) => other.rows.length > 0);

  return (
    <section className="hours" aria-labelledby="hours-title">
      <h2 id="hours-title">{t(locale, "hours.title")}</h2>
      {rows.length === 0 ? (
        <p className="muted">{t(locale, "hours.notProvided")}</p>
      ) : (
        <WeekHours
          locale={locale}
          week={weekOf(locale, rows, t(locale, "hours.allDay"))}
          special={hours.special.map((row) => ({
            dateFrom: row.dateFrom,
            dateTo: row.dateTo,
            text: specialText(locale, row),
          }))}
        />
      )}
      {others.map((other) => (
        <Fragment key={other.title}>
          <h3>{t(locale, other.title)}</h3>
          <ul className="special-hours">
            {dayRunsOf(weekOf(locale, other.rows, t(locale, "hours.allDay"))).map((run) => (
              <li key={run.first}>
                {daysText(locale, run)}: {run.intervals}
              </li>
            ))}
          </ul>
        </Fragment>
      ))}
      {hours.special.length > 0 && (
        <>
          <h3>{t(locale, "hours.special")}</h3>
          <ul className="special-hours">
            {hours.special.map((row) => (
              <li key={`${row.dateFrom}-${row.kind}-${row.opensAt ?? ""}`}>
                {specialDatesText(locale, row)}: {specialText(locale, row)}
                {row.note && <span className="muted"> · {row.note}</span>}
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}

function daysText(locale: Locale, { first, last, days }: DayRun): string {
  if (days === ISO_WEEK.length) return t(locale, "hours.everyDay");
  return days === 1 ? first : `${first} – ${last}`;
}

function specialText(locale: Locale, row: PublicBranch["hours"]["special"][number]): string {
  if (row.kind === "SPECIAL_HOURS" && row.opensAt !== null && row.closesAt !== null) {
    return intervalText(locale, row.opensAt, row.closesAt);
  }
  return t(locale, row.kind === "EMERGENCY_ONLY" ? "hours.emergencyOnly" : "hours.closedDay");
}
