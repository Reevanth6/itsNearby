"use client";

import { useId } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { useProviderLocale } from "../ProviderLocale";

// A branch form's text field (ST-053 slices c1, c2; design §12): its label, a hint, and its problem
// under it, read with the field (`aria-describedby`) and marked for focus on a refused send (U51).

export function TextInput(props: {
  label: ProviderCopyKey;
  /** The label's placeholders ("Phone number {number}"). */
  labelValues?: Record<string, string | number>;
  /** A line under the label, read with the field. */
  hint?: string;
  value: string;
  problem: string | undefined;
  isDisabled: boolean;
  inputMode?: "numeric" | "decimal" | "tel" | "email";
  /** A native date or time picker (slice d); text otherwise. */
  type?: "date" | "time";
  min?: string;
  max?: string;
  maxLength?: number;
  lang?: "kn";
  onChange: (value: string) => void;
}) {
  const { locale } = useProviderLocale();
  const id = useId();
  const errorId = `${id}-error`;
  const hintId = `${id}-hint`;
  const described = [
    props.hint === undefined ? null : hintId,
    props.problem === undefined ? null : errorId,
  ].filter((part) => part !== null);
  return (
    <div>
      <label htmlFor={id}>{tp(locale, props.label, props.labelValues)}</label>
      {props.hint !== undefined && <p id={hintId}>{props.hint}</p>}
      <input
        id={id}
        type={props.type ?? "text"}
        min={props.min}
        max={props.max}
        maxLength={props.maxLength}
        value={props.value}
        inputMode={props.inputMode}
        lang={props.lang}
        disabled={props.isDisabled}
        aria-invalid={props.problem !== undefined}
        aria-describedby={described.length === 0 ? undefined : described.join(" ")}
        onChange={(event) => props.onChange(event.target.value)}
      />
      {props.problem !== undefined && <p id={errorId}>{props.problem}</p>}
    </div>
  );
}
