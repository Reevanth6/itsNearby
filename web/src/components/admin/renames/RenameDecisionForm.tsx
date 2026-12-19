"use client";

import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import type { RenameDecision } from "@/lib/business-rename-api";
import { APPROVE_REASON_LABELS, RENAME_COPY, REJECT_REASON_LABELS } from "./labels";
import { AuditNote, MIN_NOTE, ProblemText, invalidOn, type Problem } from "../branches/AuditNote";
import { FORM_COPY } from "../branches/labels";

// A waiting rename's decision (ST-053 slice b0b, §21.3), as the branch checks decide (slice 5,
// §29): the choices are named by what they do, and the first press only says what will happen,
// since neither can be undone from the console. The API checks every rule again.

type Choice = RenameDecision["decision"];

const REASONS: Readonly<Record<Choice, Readonly<Record<string, string>>>> = {
  APPROVE: APPROVE_REASON_LABELS,
  REJECT: REJECT_REASON_LABELS,
};

const CHOICES: ReadonlyArray<{ value: Choice; label: string }> = [
  { value: "APPROVE", label: RENAME_COPY.approve },
  { value: "REJECT", label: RENAME_COPY.reject },
];

type Props = { isSending: boolean; onDecide: (decision: RenameDecision) => void };

export function RenameDecisionForm({ isSending, onDecide }: Props) {
  const ids = useId();
  const [decision, setDecision] = useState<Choice | null>(null);
  const [reasonCode, setReasonCode] = useState("");
  const [note, setNote] = useState("");
  const [problem, setProblem] = useState<Problem | null>(null);
  const [isConfirming, setIsConfirming] = useState(false);
  const firstChoice = useRef<HTMLInputElement>(null);
  const reasonField = useRef<HTMLSelectElement>(null);
  const noteField = useRef<HTMLTextAreaElement>(null);
  // A sent decision ends the confirmation: after a refusal, the next press asks again.
  useEffect(() => {
    if (isSending) setIsConfirming(false);
  }, [isSending]);

  // §21.3: a REJECT explains itself (OTHER is a REJECT reason).
  const isNoteRequired = decision === "REJECT";

  function refuse(next: Problem, field: HTMLElement | null) {
    setProblem(next);
    setIsConfirming(false);
    field?.focus();
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (decision === null) {
      return refuse({ field: "decision", text: FORM_COPY.noDecision }, firstChoice.current);
    }
    if (reasonCode === "") {
      return refuse({ field: "reason", text: FORM_COPY.noReason }, reasonField.current);
    }
    if (isNoteRequired && note.trim().length < MIN_NOTE) {
      return refuse({ field: "note", text: FORM_COPY.shortNote }, noteField.current);
    }
    setProblem(null);
    if (!isConfirming) return setIsConfirming(true);
    onDecide({ decision, reasonCode, note });
  }

  // A change ends the confirmation and the message about the old input.
  function changed() {
    setIsConfirming(false);
    setProblem(null);
  }

  function choose(next: Choice) {
    setDecision(next);
    setReasonCode("");
    changed();
  }

  const confirmation =
    decision === "REJECT" ? RENAME_COPY.confirmReject : RENAME_COPY.confirmApprove;
  return (
    <form onSubmit={submit} noValidate>
      <fieldset>
        <legend>{FORM_COPY.legend}</legend>
        {CHOICES.map((choice, index) => (
          <label key={choice.value}>
            <input
              ref={index === 0 ? firstChoice : undefined}
              type="radio"
              name="decision"
              value={choice.value}
              checked={decision === choice.value}
              onChange={() => choose(choice.value)}
              {...invalidOn(ids, problem, "decision")}
            />
            {choice.label}
          </label>
        ))}
      </fieldset>
      <label>
        {FORM_COPY.reason}
        <select
          ref={reasonField}
          value={reasonCode}
          onChange={(event) => {
            setReasonCode(event.target.value);
            changed();
          }}
          {...invalidOn(ids, problem, "reason")}
        >
          <option value="">{FORM_COPY.chooseReason}</option>
          {decision !== null &&
            Object.entries(REASONS[decision]).map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
        </select>
      </label>
      <AuditNote
        ids={ids}
        ref={noteField}
        isRequired={isNoteRequired}
        note={note}
        problem={problem}
        onChange={(next) => {
          setNote(next);
          changed();
        }}
      />
      <ProblemText ids={ids} problem={problem} />
      <p role="status">{isConfirming ? confirmation : ""}</p>
      <button type="submit" disabled={isSending}>
        {isSending ? FORM_COPY.saving : isConfirming ? FORM_COPY.confirm : FORM_COPY.save}
      </button>
    </form>
  );
}
