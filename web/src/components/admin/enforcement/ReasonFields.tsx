import type { ReactNode } from "react";
import { FormField } from "@/components/FormField";
import type { FieldProblems } from "@/lib/field-problems";
import { FORM_COPY } from "./labels";

// Why staff act against a business or a person, and the note for whoever looks next (ST-081 §7).

const MIN_NOTE = 10;
const MAX_NOTE = 1000;

export type StaffWhy = { reasonCode: string; note: string };

export const whyProblems = ({ reasonCode, note }: StaffWhy): FieldProblems => ({
  ...(reasonCode === "" && { reason: FORM_COPY.noReason }),
  ...(note.trim().length < MIN_NOTE && { note: FORM_COPY.shortNote }),
});

type Props = {
  ids: string;
  why: StaffWhy;
  /** The codes this change takes, each with its words. */
  reasons: ReadonlyArray<readonly [code: string, label: string]>;
  problems: FieldProblems;
  isLocked: boolean;
  /** What the chosen reason asks for besides, between it and the note. */
  children?: ReactNode;
  onChange: (why: StaffWhy) => void;
};

export function ReasonFields(props: Props) {
  const { ids, why, reasons, problems, isLocked, children, onChange } = props;
  return (
    <>
      <FormField id={`${ids}-reason`} label={FORM_COPY.reason} problem={problems.reason}>
        {(control) => (
          <select
            {...control}
            value={why.reasonCode}
            disabled={isLocked}
            onChange={(event) => onChange({ ...why, reasonCode: event.target.value })}
          >
            <option value="">{FORM_COPY.chooseReason}</option>
            {reasons.map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </select>
        )}
      </FormField>
      {children}
      <FormField
        id={`${ids}-note`}
        label={FORM_COPY.note}
        hint={FORM_COPY.noteHint}
        problem={problems.note}
      >
        {(control) => (
          <textarea
            {...control}
            value={why.note}
            maxLength={MAX_NOTE}
            disabled={isLocked}
            onChange={(event) => onChange({ ...why, note: event.target.value })}
          />
        )}
      </FormField>
    </>
  );
}
