"use client";

import { useId, useState, type FormEvent } from "react";
import type { LinkCandidate } from "@/lib/verification-api";
import { ESCALATION_LABELS } from "./labels";
import { MAX_NOTE, MIN_NOTE } from "./DecisionForm";

// AD-03's Escalate and Link to existing listing (API-90.4a/b, DEC-045; ST-052 design §27–§30).
// Both notes are internal: staff read them in the history, and the claimant never does (S-5).
// The API checks every rule again; this form only helps a reviewer get it right first time.

type Problem = { field: "reason" | "listing" | "note"; text: string };

type EscalateProps = {
  isSending: boolean;
  onEscalate: (escalation: { reasonCode: string; note: string }) => void;
};

/** Hands a standard case to the platform admins. */
export function EscalateForm({ isSending, onEscalate }: EscalateProps) {
  const ids = useId();
  const [reasonCode, setReasonCode] = useState("");
  const [note, setNote] = useState("");
  const [problem, setProblem] = useState<Problem | null>(null);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (reasonCode === "") return setProblem({ field: "reason", text: "Choose a reason." });
    if (note.trim().length < MIN_NOTE) return setProblem(noteProblem());
    setProblem(null);
    onEscalate({ reasonCode, note });
  }

  return (
    <form onSubmit={submit} aria-labelledby={`${ids}-heading`}>
      <h2 id={`${ids}-heading`}>Escalate to a platform admin</h2>
      <label>
        Escalation reason
        <select
          value={reasonCode}
          onChange={(event) => setReasonCode(event.target.value)}
          {...invalidOn(ids, problem, "reason")}
        >
          <option value="">Choose a reason</option>
          {Object.entries(ESCALATION_LABELS).map(([code, label]) => (
            <option key={code} value={code}>
              {label}
            </option>
          ))}
        </select>
      </label>
      <InternalNote
        ids={ids}
        label="Why escalate (required)"
        note={note}
        problem={problem}
        onChange={setNote}
      />
      <ProblemText ids={ids} problem={problem} />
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

/** Moves the claim from the claimant's new business to the listing it duplicates. */
export function LinkForm({ draftName, candidates, isSending, onLink }: LinkProps) {
  const ids = useId();
  const [businessId, setBusinessId] = useState("");
  const [note, setNote] = useState("");
  const [isConfirming, setIsConfirming] = useState(false);
  const [problem, setProblem] = useState<Problem | null>(null);
  const chosen = candidates.find((candidate) => candidate.businessId === businessId);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (chosen === undefined) return setProblem({ field: "listing", text: "Choose a listing." });
    if (note.trim().length < MIN_NOTE) return setProblem(noteProblem());
    setProblem(null);
    if (!isConfirming) return setIsConfirming(true);
    onLink({ businessId, note });
  }

  return (
    <form onSubmit={submit} aria-labelledby={`${ids}-heading`}>
      <h2 id={`${ids}-heading`}>Link to an existing listing</h2>
      <fieldset aria-describedby={problem?.field === "listing" ? `${ids}-problem` : undefined}>
        <legend>Listings that match &quot;{draftName}&quot;</legend>
        {candidates.map((candidate) => (
          <label key={candidate.businessId}>
            <input
              type="radio"
              name="listing"
              value={candidate.businessId}
              checked={businessId === candidate.businessId}
              disabled={!candidate.claimable}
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
      </fieldset>
      <InternalNote
        ids={ids}
        label="Why link (required)"
        note={note}
        problem={problem}
        onChange={(next) => {
          setNote(next);
          setIsConfirming(false);
        }}
      />
      <ProblemText ids={ids} problem={problem} />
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
  problem: Problem | null;
  onChange: (note: string) => void;
};

function InternalNote({ ids, label, note, problem, onChange }: NoteProps) {
  return (
    <>
      <label>
        {label}
        <textarea
          value={note}
          maxLength={MAX_NOTE}
          onChange={(event) => onChange(event.target.value)}
          {...invalidOn(ids, problem, "note", `${ids}-note-hint`)}
        />
      </label>
      <p id={`${ids}-note-hint`} className="muted">
        Internal note: the claimant won&apos;t see this.
      </p>
    </>
  );
}

function ProblemText({ ids, problem }: { ids: string; problem: Problem | null }) {
  if (problem === null) return null;
  return (
    <p id={`${ids}-problem`} role="alert">
      {problem.text}
    </p>
  );
}

function noteProblem(): Problem {
  return { field: "note", text: `Say why, in at least ${MIN_NOTE} characters.` };
}

// The error is tied to the field it is about (WCAG 3.3.1), with any hint the field already has.
function invalidOn(ids: string, problem: Problem | null, field: Problem["field"], hint?: string) {
  const isWrong = problem?.field === field;
  const describedBy = [hint, isWrong ? `${ids}-problem` : undefined].filter(Boolean).join(" ");
  return {
    "aria-invalid": isWrong,
    "aria-describedby": describedBy === "" ? undefined : describedBy,
  };
}
