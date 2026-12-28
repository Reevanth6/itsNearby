"use client";

import { useId, useRef, useState, type FormEvent } from "react";
import {
  REASONS_BY_OUTCOME,
  type GrievanceContact,
  type GrievanceDecision,
} from "@/lib/grievance-admin-api";
import { GRIEVANCE_REASON_LABELS } from "./labels";

// The ticket page's two forms (ST-080 slice 3b): revealing the contacts, with a reason the API
// audits, and the decision the complainant is told (OPS-01.3).

const REVEAL_REASON_MIN = 10;
const REVEAL_REASON_MAX = 500;
const NOTE_MIN = 10;
const NOTE_MAX = 2000;

type RevealProps = {
  isSending: boolean;
  contact: GrievanceContact | null;
  onReveal: (reason: string) => void;
};

/** Asks why before showing the unmasked contacts (security S-7); shows them once revealed. */
export function RevealForm({ isSending, contact, onReveal }: RevealProps) {
  const id = useId();
  const reasonRef = useRef<HTMLTextAreaElement>(null);
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  function submit(event: FormEvent) {
    event.preventDefault();
    if (isSending) return;
    if (reason.trim().length < REVEAL_REASON_MIN) {
      setError(`Write at least ${REVEAL_REASON_MIN} characters.`);
      reasonRef.current?.focus();
      return;
    }
    setError(null);
    onReveal(reason.trim());
  }

  if (contact !== null) {
    return (
      <section aria-labelledby={`${id}-heading`}>
        <h2 id={`${id}-heading`}>Contact details</h2>
        <p>Use these only to answer this ticket. Your reveal was recorded.</p>
        <dl>
          <dt>Email</dt>
          <dd>{contact.email ?? "Not given"}</dd>
          <dt>Phone</dt>
          <dd>{contact.phone ?? "Not given"}</dd>
        </dl>
      </section>
    );
  }
  return (
    <form aria-labelledby={`${id}-heading`} onSubmit={submit} noValidate>
      <h2 id={`${id}-heading`}>Show the contact details</h2>
      <div className="field">
        <label htmlFor={`${id}-reason`}>Why you need them (recorded with your name)</label>
        <textarea
          id={`${id}-reason`}
          ref={reasonRef}
          value={reason}
          maxLength={REVEAL_REASON_MAX}
          aria-invalid={error !== null}
          aria-describedby={error === null ? undefined : `${id}-error`}
          onChange={(event) => setReason(event.target.value)}
        />
        {error !== null && <p id={`${id}-error`}>{error}</p>}
      </div>
      <button type="submit" aria-disabled={isSending}>
        Show contact details
      </button>
    </form>
  );
}

type DecisionProps = { isSending: boolean; onDecide: (decision: GrievanceDecision) => void };

/** Resolve or reject, with a reason that fits the outcome and a note for the complainant. */
export function GrievanceDecisionForm({ isSending, onDecide }: DecisionProps) {
  const id = useId();
  const noteRef = useRef<HTMLTextAreaElement>(null);
  const [outcome, setOutcome] = useState<GrievanceDecision["outcome"]>("RESOLVED");
  const [reasonCode, setReasonCode] = useState(REASONS_BY_OUTCOME.RESOLVED[0]);
  const [note, setNote] = useState("");
  const [linked, setLinked] = useState("");
  const [error, setError] = useState<string | null>(null);

  function choose(next: GrievanceDecision["outcome"]) {
    setOutcome(next);
    setReasonCode(REASONS_BY_OUTCOME[next][0]);
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    if (isSending) return;
    if (note.trim().length < NOTE_MIN) {
      setError(`Write at least ${NOTE_MIN} characters.`);
      noteRef.current?.focus();
      return;
    }
    setError(null);
    onDecide({ outcome, reasonCode, note, linkedModerationCaseId: linked });
  }

  return (
    <form aria-labelledby={`${id}-heading`} onSubmit={submit} noValidate>
      <h2 id={`${id}-heading`}>Decision</h2>
      <fieldset>
        <legend>Outcome</legend>
        <label>
          <input
            type="radio"
            name={`${id}-outcome`}
            checked={outcome === "RESOLVED"}
            onChange={() => choose("RESOLVED")}
          />
          Resolved
        </label>
        <label>
          <input
            type="radio"
            name={`${id}-outcome`}
            checked={outcome === "REJECTED"}
            onChange={() => choose("REJECTED")}
          />
          Rejected
        </label>
      </fieldset>
      <div className="field">
        <label htmlFor={`${id}-reason`}>Reason</label>
        <select
          id={`${id}-reason`}
          value={reasonCode}
          onChange={(event) => setReasonCode(event.target.value)}
        >
          {REASONS_BY_OUTCOME[outcome].map((code) => (
            <option key={code} value={code}>
              {GRIEVANCE_REASON_LABELS[code]}
            </option>
          ))}
        </select>
      </div>
      <div className="field">
        <label htmlFor={`${id}-note`}>Note to the complainant</label>
        <textarea
          id={`${id}-note`}
          ref={noteRef}
          value={note}
          maxLength={NOTE_MAX}
          aria-invalid={error !== null}
          aria-describedby={error === null ? undefined : `${id}-error`}
          onChange={(event) => setNote(event.target.value)}
        />
        {error !== null && <p id={`${id}-error`}>{error}</p>}
      </div>
      <div className="field">
        <label htmlFor={`${id}-linked`}>Moderation case id (optional)</label>
        <input
          id={`${id}-linked`}
          value={linked}
          onChange={(event) => setLinked(event.target.value)}
        />
      </div>
      <button type="submit" aria-disabled={isSending}>
        Save the decision
      </button>
    </form>
  );
}
