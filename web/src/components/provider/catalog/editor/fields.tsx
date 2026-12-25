"use client";

import type { ReactNode } from "react";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { apiLength } from "./offer-texts";

// The editor's inputs (ST-053 slice e2; design §41.10 "The form", E2-UX8 to E2-UX12): a label, a
// hint, "Required" where it is, the problem under the input and named by it, and on the name and
// descriptions a "{count} of {max}" counter, announced only past 90 %. Texts take `dir="auto"` and
// no `maxLength`: the length is the API's (NFKC, trimmed), and a longer one is refused in words.

/** What every input needs: its id, words, problem, and whether a save holds the form. */
export type FieldFrame = {
  id: string;
  locale: Locale;
  label: string;
  hint?: string;
  isRequired?: boolean;
  problem: string | null;
  isLocked: boolean;
  /** The id of a note about the field's whole group (e3's "changed elsewhere", E3-UX4). */
  alsoDescribedBy?: string;
};

const COUNTER_SHARE = 0.9;

function describedBy(id: string, frame: FieldFrame, hasCounter = false): string | undefined {
  return idsOf(
    frame.hint === undefined ? undefined : `${id}-hint`,
    frame.problem === null ? undefined : `${id}-error`,
    hasCounter ? `${id}-counter` : undefined,
    frame.alsoDescribedBy,
  );
}

/** The ids given, joined for `aria-describedby`; none is no attribute. */
export function idsOf(...ids: (string | undefined)[]): string | undefined {
  const given = ids.filter((id) => id !== undefined);
  return given.length === 0 ? undefined : given.join(" ");
}

function Label({ frame }: { frame: FieldFrame }) {
  return (
    <label htmlFor={frame.id}>
      {/* S-100: a label may be the Taxonomy's text; isolated from the "(Required)" after it. */}
      <bdi>{frame.label}</bdi>
      {frame.isRequired === true && (
        <span className="offer-required"> ({tp(frame.locale, "wp.offer.field.required")})</span>
      )}
    </label>
  );
}

function Under({ frame }: { frame: FieldFrame }) {
  return (
    <>
      {frame.hint !== undefined && (
        <span id={`${frame.id}-hint`} className="offer-hint">
          {frame.hint}
        </span>
      )}
      {frame.problem !== null && (
        <span id={`${frame.id}-error`} className="offer-problem">
          {frame.problem}
        </span>
      )}
    </>
  );
}

type TextProps = FieldFrame & {
  value: string;
  onChange: (value: string) => void;
  /** Draws "{count} of {max} characters" (E2-UX9). */
  counterMax?: number;
  isMultiline?: boolean;
  inputMode?: "decimal" | "numeric";
};

export function TextField(props: TextProps) {
  const { id, value, onChange, counterMax, isLocked } = props;
  const common = {
    id,
    value,
    dir: "auto" as const,
    disabled: isLocked,
    "aria-invalid": props.problem !== null,
    "aria-describedby": describedBy(id, props, counterMax !== undefined),
  };
  return (
    <p className="offer-field">
      <Label frame={props} />
      {props.isMultiline === true ? (
        <textarea {...common} rows={4} onChange={(event) => onChange(event.target.value)} />
      ) : (
        <input
          {...common}
          type="text"
          inputMode={props.inputMode}
          onChange={(event) => onChange(event.target.value)}
        />
      )}
      <Under frame={props} />
      {counterMax !== undefined && (
        <Counter id={id} locale={props.locale} count={apiLength(value)} max={counterMax} />
      )}
    </p>
  );
}

function Counter(props: { id: string; locale: Locale; count: number; max: number }) {
  const text = tp(props.locale, "wp.offer.counter", { count: props.count, max: props.max });
  const isNear = props.count >= props.max * COUNTER_SHARE;
  return (
    <>
      <span id={`${props.id}-counter`} className="offer-counter">
        {text}
      </span>
      {/* Announced only near the end, so typing isn't read out letter by letter. */}
      <span role="status" className="visually-hidden">
        {isNear ? text : ""}
      </span>
    </>
  );
}

export type Option = { value: string; label: string; hint?: string };

type ChoiceProps = FieldFrame & {
  options: readonly Option[];
  value: string;
  onChange: (value: string) => void;
};

/** Radios in their own fieldset; the first takes the id, so a problem's link focuses the group. */
export function RadioGroup(props: ChoiceProps) {
  const { id, options, value, onChange } = props;
  // B6: each radio names the group's hint and problem too; a fieldset's own description isn't
  // read by every reader when a radio takes focus.
  const groupIds = describedBy(id, props);
  const radioIds = (option: Option, index: number) =>
    [option.hint === undefined ? null : `${id}-${index}-hint`, groupIds ?? null]
      .filter((part) => part !== null)
      .join(" ") || undefined;
  return (
    <fieldset className="offer-choices" aria-describedby={groupIds}>
      <legend>
        <bdi>{props.label}</bdi>
        {props.isRequired === true && (
          <span className="offer-required"> ({tp(props.locale, "wp.offer.field.required")})</span>
        )}
      </legend>
      {options.map((option, index) => (
        <p key={option.value}>
          <label>
            <input
              id={index === 0 ? id : undefined}
              type="radio"
              name={id}
              value={option.value}
              checked={value === option.value}
              disabled={props.isLocked}
              aria-describedby={radioIds(option, index)}
              onChange={() => onChange(option.value)}
            />
            {option.label}
          </label>
          {option.hint !== undefined && (
            <span id={`${id}-${index}-hint`} className="offer-hint">
              {option.hint}
            </span>
          )}
        </p>
      ))}
      <Under frame={props} />
    </fieldset>
  );
}

/** One tick box: its whole row is the target, with its problem under it. */
export function CheckField(
  props: FieldFrame & { isChecked: boolean; onChange: (isChecked: boolean) => void },
) {
  return (
    <p className="offer-check">
      <label>
        <input
          id={props.id}
          type="checkbox"
          checked={props.isChecked}
          disabled={props.isLocked}
          aria-invalid={props.problem !== null}
          aria-describedby={describedBy(props.id, props)}
          onChange={(event) => props.onChange(event.target.checked)}
        />
        {props.label}
      </label>
      <Under frame={props} />
    </p>
  );
}

/** A select whose first option is `empty` (""), for "not chosen". */
export function SelectField(props: ChoiceProps & { empty: string }) {
  return (
    <p className="offer-field">
      <Label frame={props} />
      <select
        id={props.id}
        value={props.value}
        disabled={props.isLocked}
        aria-invalid={props.problem !== null}
        aria-describedby={describedBy(props.id, props)}
        onChange={(event) => props.onChange(event.target.value)}
      >
        <option value="">{props.empty}</option>
        {props.options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
      <Under frame={props} />
    </p>
  );
}

/**
 * A group of the form, one per body group (D-E2-3, E3-UX2). On edit, `header` is its stamp and
 * what changed elsewhere, under the legend.
 */
export function Group(props: { legend: string; header?: ReactNode; children: ReactNode }) {
  return (
    <fieldset className="offer-group">
      <legend>{props.legend}</legend>
      {props.header}
      {props.children}
    </fieldset>
  );
}
