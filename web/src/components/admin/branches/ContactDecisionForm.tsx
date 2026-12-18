"use client";

import { useEffect, useId, useState, type FormEvent } from "react";
import type { BranchDecision } from "@/lib/branch-review-api";
import { AuditNote } from "./AuditNote";
import { CONTACT_COPY, FORM_COPY, PHONES_CONFIRMED } from "./labels";

// A phone-change flag's only decision (ST-051 slice 5; §29, §31, DEC-053 item 1): mark it as
// checked. The phones are public already, so the first press says it changes nothing for
// customers, and the second sends it.

type Props = { isSending: boolean; onDecide: (decision: BranchDecision) => void };

export function ContactDecisionForm({ isSending, onDecide }: Props) {
  const ids = useId();
  const [note, setNote] = useState("");
  const [isConfirming, setIsConfirming] = useState(false);

  // A sent decision ends the confirmation: after a refusal, the next press asks again.
  useEffect(() => {
    if (isSending) setIsConfirming(false);
  }, [isSending]);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!isConfirming) return setIsConfirming(true);
    onDecide({ decision: "CLEAR", reasonCode: PHONES_CONFIRMED, note });
  }

  return (
    <form onSubmit={submit} noValidate aria-label={FORM_COPY.legend}>
      <AuditNote
        ids={ids}
        isRequired={false}
        note={note}
        problem={null}
        onChange={(next) => {
          setNote(next);
          setIsConfirming(false);
        }}
      />
      <p role="status">{isConfirming ? CONTACT_COPY.confirm : ""}</p>
      <button type="submit" disabled={isSending}>
        {isSending ? FORM_COPY.saving : isConfirming ? FORM_COPY.confirm : CONTACT_COPY.action}
      </button>
    </form>
  );
}
