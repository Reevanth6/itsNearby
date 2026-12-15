import { decidingRows, intervalText, specialDatesText, weekOf } from "@/lib/hours-text";
import { t, type Locale } from "@/lib/i18n";
import type { PublicBranch } from "@/lib/profile-api";

type ProfileHoursProps = { locale: Locale; hours: PublicBranch["hours"] };

/**
 * The week's hours and the coming holidays and special hours (SCR-MC-07, 01 §4.6), rendered on the
 * server: they don't change within the 5-minute cache. Open now is the client's OpenNowLine.
 */
export function ProfileHours({ locale, hours }: ProfileHoursProps) {
  const rows = decidingRows(hours.regular);

  return (
    <section className="hours" aria-labelledby="hours-title">
      <h2 id="hours-title">{t(locale, "hours.title")}</h2>
      {rows.length === 0 ? (
        <p className="muted">{t(locale, "hours.notProvided")}</p>
      ) : (
        <dl className="week">
          {weekOf(locale, rows, t(locale, "hours.allDay")).map((day) => (
            <div key={day.dayOfWeek}>
              <dt>{day.name}</dt>
              <dd>
                {day.intervals.length === 0
                  ? t(locale, "hours.closedDay")
                  : day.intervals.join(", ")}
              </dd>
            </div>
          ))}
        </dl>
      )}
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

function specialText(locale: Locale, row: PublicBranch["hours"]["special"][number]): string {
  if (row.kind === "SPECIAL_HOURS" && row.opensAt !== null && row.closesAt !== null) {
    return intervalText(locale, row.opensAt, row.closesAt);
  }
  return t(locale, row.kind === "EMERGENCY_ONLY" ? "hours.emergencyOnly" : "hours.closedDay");
}
