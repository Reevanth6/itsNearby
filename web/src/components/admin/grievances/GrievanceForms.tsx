"use client";

import { useId, useState, type FormEvent } from "react";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import type { FieldProblems } from "@/lib/field-problems";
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

const revealProblems = ({ reason }: { reason: string }): FieldProblems =>
  reason.trim().length < REVEAL_REASON_MIN
    ? { reason: `Write at least ${REVEAL_REASON_MIN} characters.` }
    : {};
const decisionProblems = ({ note }: { note: string }): FieldProblems =>
  note.trim().length < NOTE_MIN ? { note: `Write at least ${NOTE_MIN} characters.` } : {};

type RevealProps = {
  isSending: boolean;
  contact: GrievanceContact | null;
  onReveal: (reason: string) => void;
};

/** Asks why before showing the unmasked contacts (security S-7); shows them once revealed. */
export function RevealForm({ isSending, contact, onReveal }: RevealProps) {
  const id = useId();
  const [reason, setReason] = useState("");
  const { form, problems, check } = useFieldProblems({ reason }, revealProblems);

  function submit(event: FormEvent) {
    event.preventDefault();
    if (isSending || !check()) return;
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
    <form ref={form} aria-labelledby={`${id}-heading`} onSubmit={submit} noValidate>
      <h2 id={`${id}-heading`}>Show the contact details</h2>
      <FormField
        id={`${id}-reason`}
        label="Why you need them (recorded with your name)"
        problem={problems.reason}
      >
        {(control) => (
          <textarea
            {...control}
            value={reason}
            maxLength={REVEAL_REASON_MAX}
            onChange={(event) => setReason(event.target.value)}
          />
        )}
      </FormField>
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
  const [outcome, setOutcome] = useState<GrievanceDecision["outcome"]>("RESOLVED");
  const [reasonCode, setReasonCode] = useState(REASONS_BY_OUTCOME.RESOLVED[0]);
  const [note, setNote] = useState("");
  const [linked, setLinked] = useState("");
  const { form, problems, check } = useFieldProblems({ note }, decisionProblems);

  function choose(next: GrievanceDecision["outcome"]) {
    setOutcome(next);
    setReasonCode(REASONS_BY_OUTCOME[next][0]);
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    if (isSending || !check()) return;
    onDecide({ outcome, reasonCode, note, linkedModerationCaseId: linked });
  }

  return (
    <form ref={form} aria-labelledby={`${id}-heading`} onSubmit={submit} noValidate>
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
      <FormField id={`${id}-note`} label="Note to the complainant" problem={problems.note}>
        {(control) => (
          <textarea
            {...control}
            value={note}
            maxLength={NOTE_MAX}
            onChange={(event) => setNote(event.target.value)}
          />
        )}
      </FormField>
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
