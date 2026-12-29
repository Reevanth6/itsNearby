"use client";

import { useEffect, useId, useState, type FormEvent } from "react";
import { FieldError } from "@/components/FieldError";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import type { ReviewDecision } from "@/lib/business-review-api";
import type { DecisionCopy } from "./copy";
import { AuditNote, decisionProblems } from "../branches/AuditNote";
import { FORM_COPY } from "../branches/labels";

// The decision on a waiting name (ST-053 slice b0b, §21.3) or website (ST-121), as the branch
// checks decide (slice 5, §29): the choices are named by what they do, and the first press only
// says what will happen, since the owner's request is gone after either. The API checks every rule
// again.

type Choice = ReviewDecision["decision"];

type Props = {
  copy: DecisionCopy;
  isSending: boolean;
  onDecide: (decision: ReviewDecision) => void;
};

export function ReviewDecisionForm({ copy, isSending, onDecide }: Props) {
  const choices: ReadonlyArray<{ value: Choice; label: string }> = [
    { value: "APPROVE", label: copy.approve },
    { value: "REJECT", label: copy.reject },
  ];
  const ids = useId();
  const [decision, setDecision] = useState<Choice | null>(null);
  const [reasonCode, setReasonCode] = useState("");
  const [note, setNote] = useState("");
  const [isConfirming, setIsConfirming] = useState(false);
  // A sent decision ends the confirmation: after a refusal, the next press asks again.
  useEffect(() => {
    if (isSending) setIsConfirming(false);
  }, [isSending]);

  // §21.3: a REJECT explains itself (OTHER is a REJECT reason).
  const isNoteRequired = decision === "REJECT";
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

  // Any change ends the confirmation.
  function choose(next: Choice) {
    setDecision(next);
    setReasonCode("");
    setIsConfirming(false);
  }

  const confirmation = decision === "REJECT" ? copy.confirmReject : copy.confirmApprove;
  const wrong = {
    "aria-invalid": problems.decision !== undefined,
    "aria-describedby": problems.decision && `${ids}-decision-error`,
  };
  return (
    <form ref={form} onSubmit={submit} noValidate>
      <fieldset>
        <legend>{FORM_COPY.legend}</legend>
        {choices.map((choice) => (
          <label key={choice.value}>
            <input
              type="radio"
              name="decision"
              value={choice.value}
              checked={decision === choice.value}
              onChange={() => choose(choice.value)}
              {...wrong}
            />
            {choice.label}
          </label>
        ))}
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
              Object.entries(copy.reasons[decision]).map(([code, label]) => (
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
