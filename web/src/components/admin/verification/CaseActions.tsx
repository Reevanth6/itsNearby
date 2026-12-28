"use client";

import { useId, useState, type FormEvent } from "react";
import { FieldError } from "@/components/FieldError";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import type { FieldProblems } from "@/lib/field-problems";
import type { LinkCandidate } from "@/lib/verification-api";
import { MAX_NOTE, MIN_NOTE } from "./DecisionForm";
import { ESCALATION_LABELS } from "./labels";

// AD-03's Escalate and Link to existing listing (API-90.4a/b, DEC-045; ST-052 design §27–§30).
// Both notes are internal: staff read them in the history, and the claimant never does (S-5).
// The API checks every rule again; this form only helps a reviewer get it right first time.

/** Every action here says why. */
function noteProblem(note: string): FieldProblems {
  return note.trim().length < MIN_NOTE
    ? { note: `Say why, in at least ${MIN_NOTE} characters.` }
    : {};
}

type EscalateProps = {
  isSending: boolean;
  onEscalate: (escalation: { reasonCode: string; note: string }) => void;
};

const escalateProblems = (typed: { reasonCode: string; note: string }): FieldProblems => ({
  ...(typed.reasonCode === "" && { reason: "Choose a reason." }),
  ...noteProblem(typed.note),
});

/** Hands a standard case to the platform admins. */
export function EscalateForm({ isSending, onEscalate }: EscalateProps) {
  const ids = useId();
  const [reasonCode, setReasonCode] = useState("");
  const [note, setNote] = useState("");
  const { form, problems, check } = useFieldProblems({ reasonCode, note }, escalateProblems);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (check()) onEscalate({ reasonCode, note });
  }

  return (
    <form ref={form} onSubmit={submit} aria-labelledby={`${ids}-heading`}>
      <h2 id={`${ids}-heading`}>Escalate to a platform admin</h2>
      <FormField id={`${ids}-reason`} label="Escalation reason" problem={problems.reason}>
        {(control) => (
          <select
            {...control}
            value={reasonCode}
            onChange={(event) => setReasonCode(event.target.value)}
          >
            <option value="">Choose a reason</option>
            {Object.entries(ESCALATION_LABELS).map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </select>
        )}
      </FormField>
      <InternalNote
        ids={ids}
        label="Why escalate (required)"
        note={note}
        problem={problems.note}
        onChange={setNote}
      />
      <button type="submit" disabled={isSending}>
        {isSending ? "Sending…" : "Escalate"}
      </button>
    </form>
  );
}

type LinkProps = {
  draftName: string;
  candidates: LinkCandidate[];
  isSending: boolean;
  onLink: (link: { businessId: string; note: string }) => void;
};

const linkProblems = (typed: {
  chosen: LinkCandidate | undefined;
  note: string;
}): FieldProblems => ({
  ...(typed.chosen === undefined && { listing: "Choose a listing." }),
  ...noteProblem(typed.note),
});

/** Moves the claim from the claimant's new business to the listing it duplicates. */
export function LinkForm({ draftName, candidates, isSending, onLink }: LinkProps) {
  const ids = useId();
  const [businessId, setBusinessId] = useState("");
  const [note, setNote] = useState("");
  const [isConfirming, setIsConfirming] = useState(false);
  const chosen = candidates.find((candidate) => candidate.businessId === businessId);
  const { form, problems, check } = useFieldProblems({ chosen, note }, linkProblems);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!check()) return;
    if (!isConfirming) return setIsConfirming(true);
    onLink({ businessId, note });
  }

  const isListingMissing = problems.listing !== undefined;
  return (
    <form ref={form} onSubmit={submit} aria-labelledby={`${ids}-heading`}>
      <h2 id={`${ids}-heading`}>Link to an existing listing</h2>
      <fieldset>
        <legend>Listings that match &quot;{draftName}&quot;</legend>
        {candidates.map((candidate) => (
          <label key={candidate.businessId}>
            <input
              type="radio"
              name="listing"
              value={candidate.businessId}
              checked={businessId === candidate.businessId}
              disabled={!candidate.claimable}
              aria-describedby={isListingMissing ? `${ids}-listing-error` : undefined}
              {...{ "aria-invalid": isListingMissing }}
              onChange={() => {
                setBusinessId(candidate.businessId);
                setIsConfirming(false);
              }}
            />
            {candidate.name}
            {candidate.localityName === null ? "" : `, ${candidate.localityName}`} (
            {candidate.matchScore === "HIGH" ? "strong match" : "possible match"}
            {candidate.claimable ? "" : "; has a verified owner"})
          </label>
        ))}
        <FieldError id={`${ids}-listing-error`}>{problems.listing}</FieldError>
      </fieldset>
      <InternalNote
        ids={ids}
        label="Why link (required)"
        note={note}
        problem={problems.note}
        onChange={(next) => {
          setNote(next);
          setIsConfirming(false);
        }}
      />
      {isConfirming && chosen !== undefined && (
        <p role="status">
          The claim will move from &quot;{draftName}&quot; to &quot;{chosen.name}&quot;, and &quot;
          {draftName}&quot; will be archived. The claimant is told which listing their claim is now
          for. Press the button again to confirm.
        </p>
      )}
      <button type="submit" disabled={isSending}>
        {isSending ? "Sending…" : isConfirming ? "Confirm the link" : "Link the claim"}
      </button>
    </form>
  );
}

type NoteProps = {
  ids: string;
  label: string;
  note: string;
  problem: string | undefined;
  onChange: (note: string) => void;
};

function InternalNote({ ids, label, note, problem, onChange }: NoteProps) {
  return (
    <FormField
      id={`${ids}-note`}
      label={label}
      hint="Internal note: the claimant won't see this."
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
