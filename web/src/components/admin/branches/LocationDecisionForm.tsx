"use client";

import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import type { BranchDecision } from "@/lib/branch-review-api";
import { AuditNote, MIN_NOTE, ProblemText, invalidOn, type Problem } from "./AuditNote";
import {
  CLEAR_REASON_LABELS,
  FORM_COPY,
  LOCATION_COPY,
  REJECT_REASON_LABELS,
  type LocationVariant,
} from "./labels";

// A flagged location's decision (ST-051 slice 5; §29, §31, S-16). The choices are named by what
// they do for this branch's status, and the first press only says what will happen: neither can be
// undone from the console. The API checks every rule again.

type Choice = BranchDecision["decision"];

const REASONS: Readonly<Record<Choice, Readonly<Record<string, string>>>> = {
  CLEAR: CLEAR_REASON_LABELS,
  REJECT: REJECT_REASON_LABELS,
};

type Props = {
  variant: LocationVariant;
  isSending: boolean;
  onDecide: (decision: BranchDecision) => void;
};

export function LocationDecisionForm({ variant, isSending, onDecide }: Props) {
  const ids = useId();
  const copy = LOCATION_COPY[variant];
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

  // §31: a note is required for every REJECT and for OTHER (OTHER is a REJECT reason).
  const isNoteRequired = decision === "REJECT" || reasonCode === "OTHER";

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

  // A change ends the confirmation (§29) and the message about the old input.
  function changed() {
    setIsConfirming(false);
    setProblem(null);
  }

  function choose(next: Choice) {
    setDecision(next);
    setReasonCode("");
    changed();
  }

  const confirmation = decision === "REJECT" ? copy.confirmReject : copy.confirmClear;
  return (
    <form onSubmit={submit} noValidate>
      <fieldset>
        <legend>{FORM_COPY.legend}</legend>
        <label>
          <input
            ref={firstChoice}
            type="radio"
            name="decision"
            value="CLEAR"
            checked={decision === "CLEAR"}
            onChange={() => choose("CLEAR")}
            {...invalidOn(ids, problem, "decision")}
          />
          {copy.clear}
        </label>
        <label>
          <input
            type="radio"
            name="decision"
            value="REJECT"
            checked={decision === "REJECT"}
            onChange={() => choose("REJECT")}
            {...invalidOn(ids, problem, "decision")}
          />
          {copy.reject}
        </label>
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
