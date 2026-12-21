"use client";

import { useId } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { useProviderLocale } from "../ProviderLocale";

// A branch form's text field (ST-053 slice c1; design §12): its label, and its problem under it,
// read with the field (`aria-describedby`) and marked for focus on a refused send (U51).

export function TextInput(props: {
  label: ProviderCopyKey;
  value: string;
  problem: string | undefined;
  isDisabled: boolean;
  inputMode?: "numeric";
  lang?: "kn";
  onChange: (value: string) => void;
}) {
  const { locale } = useProviderLocale();
  const id = useId();
  const errorId = `${id}-error`;
  return (
    <div>
      <label htmlFor={id}>{tp(locale, props.label)}</label>
      <input
        id={id}
        type="text"
        value={props.value}
        inputMode={props.inputMode}
        lang={props.lang}
        disabled={props.isDisabled}
        aria-invalid={props.problem !== undefined}
        aria-describedby={props.problem === undefined ? undefined : errorId}
        onChange={(event) => props.onChange(event.target.value)}
      />
      {props.problem !== undefined && <p id={errorId}>{props.problem}</p>}
    </div>
  );
}
