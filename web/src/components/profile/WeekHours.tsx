"use client";

import { useId, useState } from "react";
import { indiaDate, type DayHours } from "@/lib/hours-text";
import { format, t, type Locale } from "@/lib/i18n";
import { useNow } from "./use-now";

/** A holiday or a day with its own hours, as the page says it: "Closed", "10:00 am – 1:30 pm". */
export type SpecialDay = { dateFrom: string; dateTo: string; text: string };

type WeekHoursProps = { locale: Locale; week: DayHours[]; special: SpecialDay[] };

/**
 * The week (ST-097c). A phone shows today's hours and opens the rest on a tap; a wide window shows
 * all of them (profile.css). The page is cached, so which day is today is told in the browser, and
 * a holiday's own hours win over the week's (PROV-05).
 */
export function WeekHours({ locale, week, special }: WeekHoursProps) {
  const now = useNow();
  const [isOpen, setOpen] = useState(false);
  const weekId = useId();
  const today = now === null ? null : indiaDate(now);
  const textOf = (day: DayHours) =>
    day.intervals.length === 0 ? t(locale, "hours.closedDay") : day.intervals.join(", ");
  const todayRow = week.find((day) => day.dayOfWeek === today?.dayOfWeek);
  const specialToday = special.filter(
    (day) => today !== null && day.dateFrom <= today.date && today.date <= day.dateTo,
  );

  return (
    <>
      <div className="hours-today">
        <p>
          {todayRow !== undefined &&
            format(t(locale, "hours.today"), {
              hours:
                specialToday.length > 0
                  ? specialToday.map((day) => day.text).join(", ")
                  : textOf(todayRow),
            })}
        </p>
        <button
          type="button"
          aria-expanded={isOpen}
          aria-controls={weekId}
          onClick={() => setOpen(!isOpen)}
        >
          {t(locale, isOpen ? "hours.hideWeek" : "hours.showWeek")}
        </button>
      </div>
      <dl id={weekId} className={isOpen ? "week open" : "week"}>
        {week.map((day) => (
          <div key={day.dayOfWeek} className={day === todayRow ? "today" : undefined}>
            <dt>
              {day.name}
              {day === todayRow && ` (${t(locale, "hours.todayMark")})`}
            </dt>
            <dd>{textOf(day)}</dd>
          </div>
        ))}
      </dl>
    </>
  );
}
