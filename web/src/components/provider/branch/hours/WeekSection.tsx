"use client";

import { useEffect, useRef, useState } from "react";
import {
  readSchedule,
  setHours,
  type HoursAnswer,
  type RegularHours,
} from "@/lib/branch-hours-api";
import type { BranchRefusal } from "@/lib/branches-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { problemsNow, type Refusal } from "@/lib/field-problems";
import { dayName } from "@/lib/hours-text";
import { useProviderLocale } from "../../ProviderLocale";
import { BranchRefusalLine } from "../BranchRefusalLine";
import type { BranchWrites } from "../useBranchWrites";
import { DayFieldset, problemText, rangeInputId } from "./DayFieldset";
import {
  apiProblems,
  copyDay,
  hoursBody,
  isSameWeek,
  rangeAt,
  weekOf,
  weekProblems,
  type RangeProblem,
  type WeekDraft,
  type WeekProblems,
} from "./hours-form";

// One kind's weekly hours (ST-053 slice d; design §36.2, §36.8; AC-d1 to AC-d5; UX M6). The save
// sends this kind's draft and every other kind as last read, at the version the page read (m1); a
// 400's errors[] land on the ranges they name. A draft whose saved ranges changed under it (a
// reload, another tab) is kept and flagged (m8, D-A1); a holiday's write changes only the version.

const MONDAY = 0;
const WEEKDAYS_AFTER_MONDAY = [1, 2, 3, 4];
const DAYS_AFTER_MONDAY = [1, 2, 3, 4, 5, 6];

export const KIND_TITLES: Readonly<Record<string, ProviderCopyKey>> = {
  OPENING: "wp.hours.kind.OPENING",
  SERVICE: "wp.hours.kind.SERVICE",
  EMERGENCY: "wp.hours.kind.EMERGENCY",
};

type Props = {
  kind: string;
  saved: readonly RegularHours[];
  reloads: number;
  writes: BranchWrites;
  current: () => { id: string; version: number };
  onSaved: (answer: HoursAnswer) => void;
  onReload: () => void;
};

type Copied = { label: ProviderCopyKey; before: WeekDraft };

export function WeekSection(props: Props) {
  const { locale } = useProviderLocale();
  const { kind } = props;
  const savedWeek = weekOf(props.saved, kind);
  // The draft, and the saved week it started from: stale once the saved one moved (D-A1).
  const [edit, setEdit] = useState<{ draft: WeekDraft; base: WeekDraft } | null>(null);
  const [refused, setRefused] = useState<Refusal<WeekDraft, RangeProblem> | null>(null);
  const [isOtherwise, setIsOtherwise] = useState(false);
  const [refusal, setRefusal] = useState<BranchRefusal | null>(null);
  const [isSaved, setIsSaved] = useState(false);
  const [copied, setCopied] = useState<Copied | null>(null);
  const [seenReloads, setSeenReloads] = useState(props.reloads);
  const summary = useRef<HTMLDivElement>(null);
  const [refusals, setRefusals] = useState(0);
  useEffect(() => {
    if (refusals > 0) summary.current?.focus();
  }, [refusals]);
  // A reload answers a refusal's "reload".
  if (seenReloads !== props.reloads) {
    setSeenReloads(props.reloads);
    setRefusal(null);
  }
  const week = edit?.draft ?? savedWeek;
  // A range put right leaves the list and loses its line (BUG-050).
  const problems = problemsNow(refused, week, weekProblems, rangeAt);
  const isStale = edit !== null && !isSameWeek(edit.base, savedWeek);
  const isSending = props.writes.sending === kind;
  const change = (next: WeekDraft) => {
    setIsSaved(false);
    const base = edit?.base ?? savedWeek;
    setEdit(isSameWeek(next, savedWeek) ? null : { draft: next, base });
  };
  const copyMonday = (to: number[], label: ProviderCopyKey) => {
    setCopied({ label, before: week });
    change(copyDay(week, MONDAY, to));
  };
  const refuse = (found: WeekProblems, canRecheck: boolean, otherwise: boolean) => {
    setRefused({ canRecheck, problems: found, values: week });
    setIsOtherwise(otherwise);
    setRefusals((count) => count + 1);
  };
  const save = async () => {
    setIsSaved(false);
    setRefusal(null);
    const found = weekProblems(week);
    if (Object.keys(found).length > 0) return refuse(found, true, false);
    setRefused(null);
    setIsOtherwise(false);
    const body = hoursBody(week, kind, props.saved);
    const outcome = await props.writes.run(kind, async (guard) => {
      const sent = await setHours(props.current(), body.regular, guard);
      if (sent.status !== "conflict") return sent;
      // D-A9: no key on this PUT, so a retry after a lost answer is a 412; a read says if it held.
      const latest = await readSchedule(props.current().id, guard);
      if (latest.status !== "found") return sent;
      const { version, regularHours, specialHours } = latest.value;
      const held = { status: "found" as const, value: { version, regularHours, specialHours } };
      if (isSameWeek(weekOf(regularHours, kind), week)) return held;
      props.onSaved(latest.value);
      return sent;
    });
    if (outcome === null) return;
    if (outcome.status === "found") {
      props.onSaved(outcome.value);
      setEdit(null);
      setCopied(null);
      setIsSaved(true);
    } else if (outcome.status === "invalid" && outcome.fields.length > 0) {
      const mapped = apiProblems(outcome.fields, body.origins);
      refuse(mapped.ranges, false, mapped.isOtherwise);
    } else {
      setRefusal(outcome);
    }
  };
  const title = tp(locale, KIND_TITLES[kind]!);
  const headingId = `hours-${kind}`;
  const problemKeys = Object.keys(problems);
  return (
    <section aria-labelledby={headingId}>
      <h2 id={headingId}>{title}</h2>
      {(problemKeys.length > 0 || isOtherwise) && (
        <div
          ref={summary}
          role="group"
          tabIndex={-1}
          className="error-summary"
          aria-labelledby={`${headingId}-problems`}
        >
          <p id={`${headingId}-problems`}>{tp(locale, "wp.hours.fixThese")}</p>
          <ul>
            {problemKeys.map((key) => (
              <li key={key}>
                <a href={`#${rangeInputId(kind, key)}`}>
                  {dayName(locale, Number(key.split(":")[0]) + 1)}:{" "}
                  {problemText(locale, problems[key]!)}
                </a>
              </li>
            ))}
            {isOtherwise && <li>{tp(locale, "wp.hours.error.otherwise")}</li>}
          </ul>
        </div>
      )}
      <div className="hours-copy">
        <button
          type="button"
          disabled={isSending}
          onClick={() => copyMonday(WEEKDAYS_AFTER_MONDAY, "wp.hours.copiedWeekdays")}
        >
          {tp(locale, "wp.hours.copyWeekdays")}
        </button>
        <button
          type="button"
          disabled={isSending}
          onClick={() => copyMonday(DAYS_AFTER_MONDAY, "wp.hours.copiedAll")}
        >
          {tp(locale, "wp.hours.copyAll")}
        </button>
      </div>
      <div role="status">
        {copied !== null && (
          <p>
            {tp(locale, copied.label)}{" "}
            <button
              type="button"
              disabled={isSending}
              onClick={() => {
                change(copied.before);
                setCopied(null);
              }}
            >
              {tp(locale, "wp.hours.undo")}
            </button>
          </p>
        )}
      </div>
      {week.map((day, index) => (
        <DayFieldset
          key={index}
          kind={kind}
          day={index}
          value={day}
          problems={problems}
          isDisabled={isSending}
          onChange={(next) => change(week.map((old, at) => (at === index ? next : old)))}
        />
      ))}
      {isStale && <p role="alert">{tp(locale, "wp.branch.changedElsewhere")}</p>}
      <BranchRefusalLine refusal={refusal} onReload={props.onReload} />
      <button
        type="button"
        className="primary"
        disabled={isSending || edit === null}
        aria-busy={isSending}
        onClick={() => void save()}
      >
        {tp(locale, "wp.hours.save", { kind: title })}
      </button>
      <p role="status">{isSaved ? tp(locale, "wp.common.saved") : ""}</p>
    </section>
  );
}
