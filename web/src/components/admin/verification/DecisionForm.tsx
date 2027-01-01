"use client";

import { useId, useState, type FormEvent } from "react";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import type { FieldProblems } from "@/lib/field-problems";
import type { CaseEvidence, Decision } from "@/lib/verification-api";
import { EVIDENCE_TYPE_LABELS, labelOf } from "./labels";

// UX-AD-03: every decision has a reason code; a rejection, a request for information and a denied
// appeal say why in a note the claimant reads (OPS-01.3). The internal note stays with staff (S-5).
// The codes and limits are the API's (VerificationDecisions.cs); the API checks them again.

type Choice = {
  label: string;
  reasons: ReadonlyArray<readonly [string, string]>;
  needsNote: boolean;
};

export const DECISIONS: Readonly<Record<string, Choice>> = {
  APPROVE: {
    label: "Approve",
    needsNote: false,
    reasons: [
      ["DOCUMENTS_VERIFIED", "Documents verified"],
      ["PHONE_VERIFIED", "Business phone verified"],
      ["STOREFRONT_VERIFIED", "Storefront verified"],
    ],
  },
  REJECT: {
    label: "Reject",
    needsNote: true,
    reasons: [
      ["INSUFFICIENT_EVIDENCE", "Not enough evidence"],
      ["MISMATCH", "Evidence doesn't match the business"],
      ["SUSPECTED_FRAUD", "Suspected fraud"],
      ["DUPLICATE", "Duplicate claim"],
      ["OTHER", "Other"],
    ],
  },
  REQUEST_INFO: {
    label: "Ask for more information",
    needsNote: true,
    reasons: [
      ["MORE_EVIDENCE_NEEDED", "More evidence needed"],
      ["UNREADABLE_DOCUMENT", "A document can't be read"],
      ["NAME_MISMATCH", "The name doesn't match"],
    ],
  },
  UPHOLD: {
    label: "Uphold the appeal (review again)",
    needsNote: false,
    reasons: [
      ["NEW_EVIDENCE", "New evidence"],
      ["DECISION_ERROR", "The decision was wrong"],
    ],
  },
  DENY: {
    label: "Deny the appeal",
    needsNote: true,
    reasons: [
      ["NO_NEW_EVIDENCE", "Nothing new"],
      ["DECISION_CONFIRMED", "The decision stands"],
    ],
  },
};

const ON_CLAIM = ["APPROVE", "REJECT", "REQUEST_INFO"];
const ON_APPEAL = ["UPHOLD", "DENY"];
const EVIDENCE_STATUSES: ReadonlyArray<readonly [string, string]> = [
  ["ACCEPTED", "Accepted"],
  ["INSUFFICIENT", "Not enough"],
  ["REJECTED", "Rejected"],
];
export const MIN_NOTE = 10;
export const MAX_NOTE = 1000;
export const MAX_INTERNAL_NOTE = 2000;

type Typed = { needsNote: boolean; reasonCode: string; note: string };

const problemsOf = ({ needsNote, reasonCode, note }: Typed): FieldProblems => ({
  ...(reasonCode === "" && { reason: "Choose a reason." }),
  ...(needsNote &&
    note.trim().length < MIN_NOTE && {
      note: `Tell the claimant why, in at least ${MIN_NOTE} characters.`,
    }),
});

type Props = {
  isAppeal: boolean;
  evidence: CaseEvidence[];
  isSending: boolean;
  onDecide: (decision: Decision) => void;
};

export function DecisionForm({ isAppeal, evidence, isSending, onDecide }: Props) {
  const ids = useId();
  // A deleted file takes no status, also one that was chosen before the file went (DEC-128).
  const kept = evidence.filter((item) => !item.isPurged);
  const decisions = isAppeal ? ON_APPEAL : ON_CLAIM;
  const [decision, setDecision] = useState(decisions[0]);
  const [reasonCode, setReasonCode] = useState("");
  const [note, setNote] = useState("");
  const [internalNote, setInternalNote] = useState("");
  const [evidenceStatuses, setEvidenceStatuses] = useState<Record<string, string>>({});
  const choice = DECISIONS[decision];
  const { form, problems, check } = useFieldProblems(
    { needsNote: choice.needsNote, reasonCode, note },
    problemsOf,
  );

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!check()) return;
    onDecide({
      decision,
      reasonCode,
      note,
      internalNote,
      evidenceDecisions: Object.entries(evidenceStatuses)
        .filter(([id, status]) => status !== "" && kept.some((item) => item.id === id))
        .map(([evidenceId, status]) => ({ evidenceId, status })),
    });
  }

  return (
    <form ref={form} onSubmit={submit}>
      <fieldset>
        <legend>Decision</legend>
        {decisions.map((code) => (
          <label key={code}>
            <input
              type="radio"
              name="decision"
              value={code}
              checked={decision === code}
              onChange={() => {
                setDecision(code);
                setReasonCode("");
              }}
            />
            {DECISIONS[code].label}
          </label>
        ))}
      </fieldset>
      <FormField id={`${ids}-reason`} label="Reason" problem={problems.reason}>
        {(control) => (
          <select
            {...control}
            value={reasonCode}
            onChange={(event) => setReasonCode(event.target.value)}
          >
            <option value="">Choose a reason</option>
            {choice.reasons.map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </select>
        )}
      </FormField>
      <FormField
        id={`${ids}-note`}
        label={`Note to the claimant ${choice.needsNote ? "(required)" : "(optional)"}`}
        hint="The claimant sees this note."
        problem={problems.note}
      >
        {(control) => (
          <textarea
            {...control}
            value={note}
            maxLength={MAX_NOTE}
            onChange={(event) => setNote(event.target.value)}
          />
        )}
      </FormField>
      <FormField
        id={`${ids}-internal`}
        label="Internal note (staff only, never shown to the claimant)"
      >
        {(control) => (
          <textarea
            {...control}
            value={internalNote}
            maxLength={MAX_INTERNAL_NOTE}
            onChange={(event) => setInternalNote(event.target.value)}
          />
        )}
      </FormField>
      {kept.length > 0 && (
        <fieldset>
          <legend>Evidence (optional)</legend>
          {kept.map((item) => (
            <label key={item.id}>
              {labelOf(EVIDENCE_TYPE_LABELS, item.evidenceType)}
              <select
                value={evidenceStatuses[item.id] ?? ""}
                onChange={(event) =>
                  setEvidenceStatuses({ ...evidenceStatuses, [item.id]: event.target.value })
                }
              >
                <option value="">Leave as it is</option>
                {EVIDENCE_STATUSES.map(([code, label]) => (
                  <option key={code} value={code}>
                    {label}
                  </option>
                ))}
              </select>
            </label>
          ))}
        </fieldset>
      )}
      <button type="submit" disabled={isSending}>
        {isSending ? "Sending…" : "Record decision"}
      </button>
    </form>
  );
}
