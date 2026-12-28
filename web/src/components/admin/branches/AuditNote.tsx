import type { Ref } from "react";
import { FORM_COPY } from "./labels";

// The staff note of a branch decision (ST-051 slice 5; §29, S-16). It goes to the audit log
// through the masking writer; the owner never reads it. The limits are the API's (§31).

export const MIN_NOTE = 10;
export const MAX_NOTE = 500;

export type Problem = { field: "decision" | "reason" | "note"; text: string };

type Props = {
  ids: string;
  ref?: Ref<HTMLTextAreaElement>;
  isRequired: boolean;
  note: string;
  problem: Problem | null;
  onChange: (note: string) => void;
};

export function AuditNote({ ids, ref, isRequired, note, problem, onChange }: Props) {
  return (
    <div className="field">
      <label htmlFor={`${ids}-note`}>
        {FORM_COPY.note} {isRequired ? "(required)" : "(optional)"}
      </label>
      <textarea
        id={`${ids}-note`}
        ref={ref}
        value={note}
        maxLength={MAX_NOTE}
        onChange={(event) => onChange(event.target.value)}
        {...invalidOn(ids, problem, "note", `${ids}-note-hint`)}
      />
      <p id={`${ids}-note-hint`} className="muted">
        {FORM_COPY.noteHint}
      </p>
    </div>
  );
}

export function ProblemText({ ids, problem }: { ids: string; problem: Problem | null }) {
  if (problem === null) return null;
  return (
    <p id={`${ids}-problem`} role="alert">
      {problem.text}
    </p>
  );
}

/** The error is tied to the field it is about (WCAG 3.3.1), with any hint the field already has. */
export function invalidOn(
  ids: string,
  problem: Problem | null,
  field: Problem["field"],
  hint?: string,
) {
  const isWrong = problem?.field === field;
  const describedBy = [hint, isWrong ? `${ids}-problem` : undefined].filter(Boolean).join(" ");
  return {
    "aria-invalid": isWrong,
    "aria-describedby": describedBy === "" ? undefined : describedBy,
  };
}
