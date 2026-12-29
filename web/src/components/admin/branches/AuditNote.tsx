import { FormField } from "@/components/FormField";
import type { FieldProblems } from "@/lib/field-problems";
import { FORM_COPY } from "./labels";

// The staff note of a branch decision (ST-051 slice 5; §29, S-16). It goes to the audit log
// through the masking writer; the owner never reads it. The limits are the API's (§31).

export const MIN_NOTE = 10;
export const MAX_NOTE = 500;

type Decision = {
  decision: string | null;
  reasonCode: string;
  note: string;
  isNoteRequired: boolean;
};

/** What a branch's or a new name's decision lacks; its reasons come with the decision. */
export function decisionProblems(typed: Decision): FieldProblems {
  if (typed.decision === null) return { decision: FORM_COPY.noDecision };
  return {
    ...(typed.reasonCode === "" && { reason: FORM_COPY.noReason }),
    ...(typed.isNoteRequired &&
      typed.note.trim().length < MIN_NOTE && { note: FORM_COPY.shortNote }),
  };
}

type Props = {
  ids: string;
  isRequired: boolean;
  note: string;
  problem?: string;
  onChange: (note: string) => void;
};

export function AuditNote({ ids, isRequired, note, problem, onChange }: Props) {
  return (
    <FormField
      id={`${ids}-note`}
      label={`${FORM_COPY.note} ${isRequired ? "(required)" : "(optional)"}`}
      hint={FORM_COPY.noteHint}
      problem={problem}
    >
      {(control) => (
        <textarea
          {...control}
          value={note}
          maxLength={MAX_NOTE}
          onChange={(event) => onChange(event.target.value)}
        />
      )}
    </FormField>
  );
}
