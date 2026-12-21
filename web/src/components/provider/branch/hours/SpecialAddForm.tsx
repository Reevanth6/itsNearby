"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import { CLOSED, SPECIAL_KINDS, type NewSpecialHours } from "@/lib/branch-hours-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { branchHoursPath } from "../../paths";
import { useProviderLocale } from "../../ProviderLocale";
import { useBusiness } from "../../useProviderBusiness";
import { TextInput } from "../TextInput";
import type { BranchWrites } from "../useBranchWrites";
import {
  addToBranches,
  isRetryable,
  specialKeys,
  type AddReport,
  type AddResult,
  type Target,
} from "./special-add";
import {
  daysAfter,
  emptySpecial,
  MAX_DAYS_AHEAD,
  MAX_NOTE_LENGTH,
  specialProblems,
  specialRowOf,
  type SpecialField,
  type SpecialProblems,
  type SpecialValues,
} from "./special-form";
import { KIND_LABELS } from "./SpecialList";

// Adding a holiday or special hours (ST-053 slice d; design §36.3, §36.8 items 5–7; AC-d6, AC-d7,
// AC-d8; q12; security S-67, S-68, S-70, S-71): this branch first, then the other branches chosen
// from API-40.6b's list for this business only, one at a time under one write, with a result for
// each and "Try again" for those worth it.

const REASONS: Readonly<Record<Exclude<AddResult, "added">, ProviderCopyKey>> = {
  overlap: "wp.special.result.overlap",
  limit: "wp.special.result.limit",
  noAccess: "wp.special.result.noAccess",
  invalid: "wp.special.result.invalid",
  unreached: "wp.special.result.unreached",
  notSent: "wp.special.result.notSent",
  refused: "wp.special.result.refused",
};

type Props = {
  current: Target;
  /** API-40.6b's other branches of this business (S-70), or none while it is read. */
  others: readonly Target[];
  /** How many other branches there are; more than shown when cut to 50. */
  otherCount: number;
  today: string;
  writes: BranchWrites;
  refresh: (guard: CallGuard) => Promise<void>;
};

type Attempt = { row: NewSpecialHours; report: AddReport };

export function SpecialAddForm(props: Props) {
  const { locale } = useProviderLocale();
  const [values, setValues] = useState<SpecialValues>(emptySpecial(CLOSED));
  const [problems, setProblems] = useState<SpecialProblems>({});
  const [isForOthers, setIsForOthers] = useState(false);
  const [unticked, setUnticked] = useState<ReadonlySet<string>>(new Set());
  const [attempt, setAttempt] = useState<Attempt | null>(null);
  const keys = useRef(specialKeys());
  const form = useRef<HTMLFormElement>(null);
  const [refusals, setRefusals] = useState(0);
  useEffect(() => {
    if (refusals > 0) form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [refusals]);
  const isSending = props.writes.sending === "special-add";
  const chosen = isForOthers ? props.others.filter((other) => !unticked.has(other.id)) : [];
  const change = (next: SpecialValues) => {
    // S-68: another form is another request; no kept key may replay the last one, and S-73: no
    // "Try again" may send the last attempt's row once the form says something else.
    keys.current.clear();
    setAttempt(null);
    setValues(next);
  };
  const send = async (targets: readonly Target[], row: NewSpecialHours) => {
    const outcome = await props.writes.run("special-add", async (guard) => {
      const sent = await addToBranches(targets, row, keys.current, guard);
      if (sent.report.some((entry) => entry.result === "added")) await props.refresh(guard);
      return { status: "found" as const, value: sent };
    });
    if (outcome?.status !== "found") return;
    const { report, first } = outcome.value;
    setAttempt({ row, report });
    if (first?.status === "invalid" && targets[0]?.id === props.current.id) {
      setProblems(fieldProblemsOf(first.fields));
      setRefusals((count) => count + 1);
    } else if (report.every((entry) => entry.result === "added")) {
      setValues(emptySpecial(values.kind));
    }
  };
  const submit = () => {
    setAttempt(null);
    const found = specialProblems(values, props.today);
    setProblems(found);
    if (Object.keys(found).length > 0) return setRefusals((count) => count + 1);
    void send([props.current, ...chosen], specialRowOf(values));
  };
  const field = (name: SpecialField) => ({
    value: values[name],
    problem:
      problems[name] === undefined ? undefined : tp(locale, problems[name] as ProviderCopyKey),
    isDisabled: isSending,
    onChange: (next: string) => change({ ...values, [name]: next }),
  });
  return (
    <form
      ref={form}
      noValidate
      aria-labelledby="special-add"
      onSubmit={(event) => {
        event.preventDefault();
        submit();
      }}
    >
      <h3 id="special-add">{tp(locale, "wp.special.add")}</h3>
      <TextInput label="wp.special.from" type="date" min={props.today} {...field("dateFrom")} />
      <TextInput
        label="wp.special.to"
        type="date"
        min={props.today}
        max={daysAfter(props.today, MAX_DAYS_AHEAD)}
        {...field("dateTo")}
      />
      <fieldset>
        <legend>{tp(locale, "wp.special.kindLabel")}</legend>
        {SPECIAL_KINDS.map((kind) => (
          <label key={kind}>
            <input
              type="radio"
              name="special-kind"
              checked={values.kind === kind}
              disabled={isSending}
              onChange={() => change({ ...values, kind })}
            />
            {tp(locale, KIND_LABELS[kind]!)}
          </label>
        ))}
      </fieldset>
      {values.kind !== CLOSED && (
        <>
          <TextInput label="wp.hours.opens" type="time" {...field("opensAt")} />
          <TextInput label="wp.hours.closes" type="time" {...field("closesAt")} />
        </>
      )}
      <TextInput
        label="wp.special.note"
        hint={tp(locale, "wp.special.noteHint")}
        maxLength={MAX_NOTE_LENGTH}
        {...field("note")}
      />
      {props.others.length > 0 && (
        <OtherBranches
          others={props.others}
          otherCount={props.otherCount}
          isForOthers={isForOthers}
          unticked={unticked}
          isDisabled={isSending}
          onForOthers={setIsForOthers}
          onUnticked={setUnticked}
        />
      )}
      <button type="submit" disabled={isSending} aria-busy={isSending}>
        {chosen.length === 0
          ? tp(locale, "wp.special.submit")
          : tp(locale, "wp.special.submitMany", { count: chosen.length + 1 })}
      </button>
      {attempt !== null && (
        <AddResults
          attempt={attempt}
          current={props.current}
          isSending={isSending}
          onRetry={(targets) => void send(targets, attempt.row)}
        />
      )}
    </form>
  );
}

function OtherBranches(props: {
  others: readonly Target[];
  otherCount: number;
  isForOthers: boolean;
  unticked: ReadonlySet<string>;
  isDisabled: boolean;
  onForOthers: (isForOthers: boolean) => void;
  onUnticked: (unticked: ReadonlySet<string>) => void;
}) {
  const { locale } = useProviderLocale();
  const toggle = (id: string) => {
    const next = new Set(props.unticked);
    if (!next.delete(id)) next.add(id);
    props.onUnticked(next);
  };
  return (
    <>
      <label>
        <input
          type="checkbox"
          checked={props.isForOthers}
          disabled={props.isDisabled}
          onChange={(event) => props.onForOthers(event.target.checked)}
        />
        {tp(locale, "wp.special.others")}
      </label>
      {props.isForOthers && (
        <fieldset>
          <legend>{tp(locale, "wp.special.othersLegend")}</legend>
          {props.otherCount > props.others.length && (
            <p>
              {tp(locale, "wp.special.othersCut", {
                shown: props.others.length,
                total: props.otherCount,
              })}
            </p>
          )}
          {props.others.map((other) => (
            <label key={other.id}>
              <input
                type="checkbox"
                checked={!props.unticked.has(other.id)}
                disabled={props.isDisabled}
                onChange={() => toggle(other.id)}
              />
              {other.name}
            </label>
          ))}
        </fieldset>
      )}
    </>
  );
}

/** q12 item 3: this branch's result apart, then the others', and "Try again" where worth it. */
function AddResults(props: {
  attempt: Attempt;
  current: Target;
  isSending: boolean;
  onRetry: (targets: Target[]) => void;
}) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const heading = useRef<HTMLHeadingElement>(null);
  const { report } = props.attempt;
  useEffect(() => heading.current?.focus(), [report]);
  const own = report.find((entry) => entry.target.id === props.current.id);
  const others = report.filter((entry) => entry.target.id !== props.current.id);
  const done = others.filter((entry) => entry.result === "added").length;
  const failed = report.filter((entry) => entry.result !== "added");
  const retry = failed.filter((entry) => isRetryable(entry.result)).map((entry) => entry.target);
  return (
    <div role="status">
      <h4 ref={heading} tabIndex={-1}>
        {tp(locale, "wp.special.result.heading")}
      </h4>
      {own !== undefined && (
        <p>
          {own.result === "added"
            ? tp(locale, "wp.special.result.here")
            : tp(locale, "wp.special.result.notHere", { reason: tp(locale, REASONS[own.result]) })}
        </p>
      )}
      {others.length > 0 && <p>{othersLine(locale, done, others.length)}</p>}
      {failed.length > 0 && (
        <ul>
          {failed
            .filter((entry) => entry.target.id !== props.current.id)
            .map(({ target, result }) => (
              <li key={target.id}>
                {target.name}: {tp(locale, REASONS[result as Exclude<AddResult, "added">])}
                {result === "overlap" && (
                  <>
                    {" "}
                    <Link href={branchHoursPath(business.id, target.id)}>
                      {tp(locale, "wp.special.result.view", { branch: target.name })}
                    </Link>
                  </>
                )}
              </li>
            ))}
        </ul>
      )}
      {retry.length > 0 && (
        <button type="button" disabled={props.isSending} onClick={() => props.onRetry(retry)}>
          {tp(locale, "wp.special.result.retry")}
        </button>
      )}
    </div>
  );
}

function othersLine(locale: Parameters<typeof tp>[0], done: number, total: number): string {
  if (done === total) return tp(locale, "wp.special.result.allOthers", { count: total });
  if (done === 0) return tp(locale, "wp.special.result.noOthers");
  return tp(locale, "wp.special.result.someOthers", { done, total });
}

/** The API's field problems as this form's; contact details in the note get their own line. */
function fieldProblemsOf(fields: readonly { field: string; code: string }[]): SpecialProblems {
  const problems: SpecialProblems = {};
  for (const { field, code } of fields) {
    const name = (["dateFrom", "dateTo", "opensAt", "closesAt", "note"] as const).find(
      (known) => known === field,
    );
    problems[name ?? "dateFrom"] =
      code === "contact_details_not_allowed"
        ? "wp.special.error.contact"
        : "wp.special.error.refused";
  }
  return problems;
}
