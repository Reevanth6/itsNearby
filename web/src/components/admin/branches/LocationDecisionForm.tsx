"use client";

import { useEffect, useId, useState, type FormEvent } from "react";
import { FieldError } from "@/components/FieldError";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import type { BranchDecision } from "@/lib/branch-review-api";
import { AuditNote, decisionProblems } from "./AuditNote";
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
  const [isConfirming, setIsConfirming] = useState(false);
  // A sent decision ends the confirmation: after a refusal, the next press asks again.
  useEffect(() => {
    if (isSending) setIsConfirming(false);
  }, [isSending]);

  // §31: a note is required for every REJECT and for OTHER (OTHER is a REJECT reason).
  const isNoteRequired = decision === "REJECT" || reasonCode === "OTHER";
  const { form, problems, check } = useFieldProblems(
    { decision, reasonCode, note, isNoteRequired },
    decisionProblems,
  );

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!check() || decision === null) return setIsConfirming(false);
    if (!isConfirming) return setIsConfirming(true);
    onDecide({ decision, reasonCode, note });
  }

  // Any change ends the confirmation (§29).
  function choose(next: Choice) {
    setDecision(next);
    setReasonCode("");
    setIsConfirming(false);
  }

  const confirmation = decision === "REJECT" ? copy.confirmReject : copy.confirmClear;
  const wrong = {
    "aria-invalid": problems.decision !== undefined,
    "aria-describedby": problems.decision && `${ids}-decision-error`,
  };
  return (
    <form ref={form} onSubmit={submit} noValidate>
      <fieldset>
        <legend>{FORM_COPY.legend}</legend>
        <label>
          <input
            type="radio"
            name="decision"
            value="CLEAR"
            checked={decision === "CLEAR"}
            onChange={() => choose("CLEAR")}
            {...wrong}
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
            {...wrong}
          />
          {copy.reject}
        </label>
        <FieldError id={`${ids}-decision-error`}>{problems.decision}</FieldError>
      </fieldset>
      <FormField id={`${ids}-reason`} label={FORM_COPY.reason} problem={problems.reason}>
        {(control) => (
          <select
            {...control}
            value={reasonCode}
            onChange={(event) => {
              setReasonCode(event.target.value);
              setIsConfirming(false);
            }}
          >
            <option value="">{FORM_COPY.chooseReason}</option>
            {decision !== null &&
              Object.entries(REASONS[decision]).map(([code, label]) => (
                <option key={code} value={code}>
                  {label}
                </option>
              ))}
          </select>
        )}
      </FormField>
      <AuditNote
        ids={ids}
        isRequired={isNoteRequired}
        note={note}
        problem={problems.note}
        onChange={(next) => {
          setNote(next);
          setIsConfirming(false);
        }}
      />
      <p role="status">{isConfirming ? confirmation : ""}</p>
      <button type="submit" disabled={isSending}>
        {isSending ? FORM_COPY.saving : isConfirming ? FORM_COPY.confirm : FORM_COPY.save}
      </button>
    </form>
  );
}
