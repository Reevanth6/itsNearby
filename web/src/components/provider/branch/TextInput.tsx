"use client";

import { useId } from "react";
import { FormField } from "@/components/FormField";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { useProviderLocale } from "../ProviderLocale";

// A branch form's text field (ST-053 slices c1, c2; design §12): its label, and under the box a
// hint and its problem, read with the field (`aria-describedby`); marked for focus on a refused
// send (U51).

export function TextInput(props: {
  label: ProviderCopyKey;
  /** The label's placeholders ("Phone number {number}"). */
  labelValues?: Record<string, string | number>;
  /** A line under the box, read with the field. */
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
  return (
    <FormField
      id={useId()}
      label={tp(locale, props.label, props.labelValues)}
      hint={props.hint}
      problem={props.problem}
    >
      {(control) => (
        <input
          {...control}
          type={props.type ?? "text"}
          min={props.min}
          max={props.max}
          maxLength={props.maxLength}
          value={props.value}
          inputMode={props.inputMode}
          lang={props.lang}
          disabled={props.isDisabled}
          onChange={(event) => props.onChange(event.target.value)}
        />
      )}
    </FormField>
  );
}
