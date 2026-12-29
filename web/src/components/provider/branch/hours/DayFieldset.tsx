"use client";

import { FieldError } from "@/components/FieldError";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { clockText, dayName } from "@/lib/hours-text";
import type { Locale } from "@/lib/i18n";
import {
  emptyRange,
  isOvernight,
  MAX_RANGES_PER_DAY,
  problemKey,
  withMode,
  type DayDraft,
  type DayMode,
  type Range,
  type RangeProblem,
  type WeekProblems,
} from "./hours-form";
import { useProviderLocale } from "../../ProviderLocale";

// One day of the weekly grid (ST-053 slice d; design §36.2; UX M6): a fieldset named by the day, a
// choice of Closed / Open at set times / Open 24 hours, and up to 3 ranges, each two native time
// inputs with the range echoed in words ("next day" for an overnight close, AC-d2).

const MODES: readonly DayMode[] = ["closed", "times", "allDay"];

const MODE_LABELS: Readonly<Record<DayMode, ProviderCopyKey>> = {
  closed: "wp.hours.mode.closed",
  times: "wp.hours.mode.times",
  allDay: "wp.hours.mode.allDay",
};

type Props = {
  kind: string;
  /** 0 for Monday. */
  day: number;
  value: DayDraft;
  problems: WeekProblems;
  isDisabled: boolean;
  onChange: (next: DayDraft) => void;
};

/** The id of a range's first input, which the error summary links to. */
export const rangeInputId = (kind: string, key: string) => `hours-${kind}-${key.replace(":", "-")}`;

export function DayFieldset(props: Props) {
  const { locale } = useProviderLocale();
  const { kind, day, value } = props;
  const name = dayName(locale, day + 1);
  const setRange = (index: number, range: Range) =>
    props.onChange({
      ...value,
      ranges: value.ranges.map((old, at) => (at === index ? range : old)),
    });
  const isFull = value.ranges.length >= MAX_RANGES_PER_DAY;
  const fullHintId = `hours-${kind}-${day}-full`;
  return (
    <fieldset className="hours-day">
      <legend>{name}</legend>
      <div className="hours-modes">
        {MODES.map((mode) => (
          <label key={mode}>
            <input
              type="radio"
              name={`hours-${kind}-${day}`}
              checked={value.mode === mode}
              disabled={props.isDisabled}
              onChange={() => props.onChange(withMode(value, mode))}
            />
            {tp(locale, MODE_LABELS[mode])}
          </label>
        ))}
      </div>
      {value.mode === "times" && (
        <>
          {value.ranges.map((range, index) => (
            <RangeRow
              key={index}
              {...{ kind, day, index, range, locale }}
              dayName={name}
              problem={props.problems[problemKey(day, index)]}
              isDisabled={props.isDisabled}
              onChange={(next) => setRange(index, next)}
              onRemove={() =>
                props.onChange({ ...value, ranges: value.ranges.filter((_, at) => at !== index) })
              }
            />
          ))}
          <button
            type="button"
            disabled={props.isDisabled || isFull}
            aria-describedby={isFull ? fullHintId : undefined}
            onClick={() => props.onChange({ ...value, ranges: [...value.ranges, emptyRange()] })}
          >
            {tp(locale, "wp.hours.add", { day: name })}
          </button>
          {isFull && <p id={fullHintId}>{tp(locale, "wp.hours.full")}</p>}
        </>
      )}
    </fieldset>
  );
}

type RangeProps = {
  kind: string;
  day: number;
  index: number;
  dayName: string;
  range: Range;
  locale: Locale;
  problem: RangeProblem | undefined;
  isDisabled: boolean;
  onChange: (next: Range) => void;
  onRemove: () => void;
};

function RangeRow(props: RangeProps) {
  const { range, locale, problem } = props;
  const key = problemKey(props.day, props.index);
  const id = rangeInputId(props.kind, key);
  const errorId = `${id}-error`;
  const number = props.index + 1;
  const isComplete = range.opensAt !== "" && range.closesAt !== "";
  const invalid =
    problem === undefined ? {} : { "aria-invalid": true, "aria-describedby": errorId };
  return (
    <div
      role="group"
      className="hours-range"
      aria-label={tp(locale, "wp.hours.range", { day: props.dayName, number })}
    >
      <label htmlFor={id}>{tp(locale, "wp.hours.opens")}</label>
      <input
        id={id}
        type="time"
        value={range.opensAt}
        disabled={props.isDisabled}
        {...invalid}
        onChange={(event) => props.onChange({ ...range, opensAt: event.target.value })}
      />
      <label htmlFor={`${id}-close`}>{tp(locale, "wp.hours.closes")}</label>
      <input
        id={`${id}-close`}
        type="time"
        value={range.closesAt === "24:00" ? "00:00" : range.closesAt}
        disabled={props.isDisabled}
        {...invalid}
        onChange={(event) => props.onChange({ ...range, closesAt: event.target.value })}
      />
      {isComplete && <p className="hours-echo">{rangeText(locale, range)}</p>}
      {problem !== undefined && (
        <FieldError id={errorId}>{problemText(locale, problem)}</FieldError>
      )}
      <button type="button" disabled={props.isDisabled} onClick={props.onRemove}>
        {isComplete
          ? tp(locale, "wp.hours.remove", { day: props.dayName, range: rangeText(locale, range) })
          : tp(locale, "wp.hours.removeEmpty", { day: props.dayName, number })}
      </button>
    </div>
  );
}

/** "9:00 am – 2:00 am next day" (AC-d2, N9). */
export function rangeText(locale: Locale, range: Range): string {
  const text = `${clockText(locale, range.opensAt)} – ${clockText(locale, range.closesAt)}`;
  return isOvernight(range) ? tp(locale, "wp.hours.nextDay", { range: text }) : text;
}

const PROBLEM_LINES: Readonly<Record<Exclude<RangeProblem["code"], "overlap">, ProviderCopyKey>> = {
  incomplete: "wp.hours.error.incomplete",
  sameTime: "wp.hours.error.sameTime",
  tooMany: "wp.hours.full",
  invalid: "wp.hours.error.invalid",
  overlapsAnother: "wp.hours.error.overlapsAnother",
};

export function problemText(locale: Locale, problem: RangeProblem): string {
  if (problem.code !== "overlap") return tp(locale, PROBLEM_LINES[problem.code]);
  const day = dayName(locale, problem.with.dayOfWeek);
  return tp(locale, "wp.hours.error.overlap", {
    day,
    range: rangeText(locale, problem.with.range),
  });
}
