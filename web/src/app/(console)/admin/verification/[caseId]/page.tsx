"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { staffBusinessPath } from "@/components/admin/enforcement/labels";
import { useMayActAsPlatformAdmin } from "@/components/admin/enforcement/useStaffRead";
import { SlaState } from "@/components/admin/SlaState";
import { appealMarksOf } from "@/components/admin/verification/appeal-files";
import { EscalateForm, LinkForm } from "@/components/admin/verification/CaseActions";
import { DecisionForm } from "@/components/admin/verification/DecisionForm";
import { EvidencePanel } from "@/components/admin/verification/EvidencePanel";
import {
  CASE_STATUS_LABELS,
  CLAIM_TYPE_LABELS,
  ESCALATION_LABELS,
  QUEUE_LABELS,
  RISK_LABELS,
  SLA_LABELS,
  countOf,
  decisionBarText,
  labelOf,
  plainOf,
} from "@/components/admin/verification/labels";
import { RefusalNotice } from "@/components/admin/verification/RefusalNotice";
import { restoreSession, useSession } from "@/lib/auth";
import { signInHref } from "@/lib/returnTo";
import {
  decide,
  escalate,
  linkClaim,
  readCase,
  takeCase,
  type Decision,
  type Outcome,
  type Refusal,
  type VerificationCase,
} from "@/lib/verification-api";

// SCR-AD-03 (AD-03; ST-052 slice 3): one case, its evidence and history, taking it, and the
// decision.
// The API decides who may act; this page only shows what it answers.

const QUEUE_PATH = "/admin/verification";
const WHEN = new Intl.DateTimeFormat("en-IN", {
  timeZone: "Asia/Kolkata",
  dateStyle: "medium",
  timeStyle: "short",
});
const OPEN_STATUSES: ReadonlySet<string> = new Set(["OPEN", "ASSIGNED", "WAITING_ON_CLAIMANT"]);
// Escalate and link (AD-03) act on a case under review, not one waiting on the claimant.
const ACTIONABLE_STATUSES: ReadonlySet<string> = new Set(["OPEN", "ASSIGNED"]);

/** API-90.4: moderators decide the standard queue; the others are a platform admin's. */
const MODERATORS_QUEUE = "STANDARD";
/** The claim an appeal is still open on; once upheld, it is reviewed as any claim (BUG-031). */
const APPEALED = "APPEALED";

function when(value: string | null): string {
  return value === null ? "not yet" : WHEN.format(new Date(value));
}

export default function VerificationCasePage() {
  const { caseId } = useParams<{ caseId: string }>();
  const session = useSession();
  const [loaded, setLoaded] = useState<Outcome<VerificationCase> | null>(null);
  const [actionRefusal, setActionRefusal] = useState<Refusal | null>(null);
  const [isSending, setIsSending] = useState(false);
  const [saved, setSaved] = useState<string | null>(null);
  const [reloads, setReloads] = useState(0);
  const mayActAsAdmin = useMayActAsPlatformAdmin();

  useEffect(() => {
    void restoreSession();
  }, []);

  useEffect(() => setSaved(null), [caseId]);

  useEffect(() => {
    if (session.status !== "signed-in") return;
    let isCurrent = true;
    void readCase(caseId).then((next) => {
      if (!isCurrent) return;
      setLoaded(next);
      setActionRefusal(null);
    });
    return () => {
      isCurrent = false;
    };
  }, [session.status, caseId, reloads]);

  function reload() {
    setReloads((count) => count + 1);
  }

  const pagePath = `${QUEUE_PATH}/${caseId}`;
  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>Verification case</h1>
        <p>
          <Link href={signInHref("en", pagePath)}>Sign in</Link> to review this case.
        </p>
      </main>
    );
  }
  if (loaded === null) return <main aria-busy="true">Loading the case…</main>;
  if (loaded.status === "refused") {
    return (
      <main>
        <h1>Verification case</h1>
        <RefusalNotice refusal={loaded.refusal} returnTo={pagePath} onRetry={reload} />
        <p>
          <Link href={QUEUE_PATH}>Back to the queue</Link>
        </p>
      </main>
    );
  }

  const found = loaded.value;
  const staffId = session.user.id;
  const isMine = found.case.assignee?.isMe === true;
  // BUG-034: null until it is known. Only a clear "no" hides the actions; the API decides.
  const mayDecide = found.case.queue === MODERATORS_QUEUE || mayActAsAdmin;
  const isCaseOpen = OPEN_STATUSES.has(found.case.status);
  const barText = decisionBarText(found.case.decisionBar);
  const isOpen = isCaseOpen && mayDecide === true && barText === null;
  const canAct =
    mayDecide === true &&
    barText === null &&
    ACTIONABLE_STATUSES.has(found.case.status) &&
    (isMine || found.case.assignee === null);

  async function take(reassign: boolean) {
    setIsSending(true);
    setActionRefusal(null);
    const outcome = await takeCase(caseId, reassign);
    // No still-mounted check in take or send, unlike the reads: after leaving, React 18
    // ignores their set-state calls and reload() starts no read, so nothing changes.
    setIsSending(false);
    if (outcome.status === "refused") setActionRefusal(outcome.refusal);
    else reload();
  }

  async function send(decision: Decision) {
    setIsSending(true);
    setActionRefusal(null);
    const outcome = await decide(caseId, found.claim.version, decision);
    setIsSending(false);
    if (outcome.status === "refused") {
      setActionRefusal(outcome.refusal);
      return;
    }
    setSaved("The decision was saved.");
    reload();
  }

  async function act(call: () => Promise<Outcome<VerificationCase>>, done: string) {
    setIsSending(true);
    setActionRefusal(null);
    const outcome = await call();
    setIsSending(false);
    if (outcome.status === "refused") {
      setActionRefusal(outcome.refusal);
      return;
    }
    setSaved(done);
    reload();
  }

  return (
    <main>
      <p>
        <Link href={QUEUE_PATH}>Back to the queue</Link>
      </p>
      <h1>{found.business.name}</h1>
      <CaseFacts found={found} />
      {found.riskSignals.length > 0 && (
        <section aria-labelledby="risk-heading">
          <h2 id="risk-heading">Risk signals</h2>
          <ul>
            {found.riskSignals.map((code) => (
              <li key={code}>{labelOf(RISK_LABELS, code)}</li>
            ))}
          </ul>
        </section>
      )}
      <EvidencePanel
        caseId={caseId}
        evidence={found.evidence}
        staffId={staffId}
        appealMarks={appealMarksOf(found.history.appeals)}
        onDeleted={() => {
          setActionRefusal(null);
          setSaved(
            "The file was deleted. If the claim is still open, choose “Ask for more information” " +
              "and ask for another paper.",
          );
          reload();
        }}
      />
      <Conflicts found={found} />
      <History found={found} />
      {saved !== null && <p role="status">{saved}</p>}
      {actionRefusal !== null && (
        <RefusalNotice refusal={actionRefusal} returnTo={pagePath} onRetry={reload} />
      )}
      {isCaseOpen && mayDecide === false && (
        <p>
          Only a Platform Admin takes and decides cases in this queue (
          {labelOf(QUEUE_LABELS, found.case.queue)}).
        </p>
      )}
      {isCaseOpen && mayDecide === true && barText !== null && <p>{barText}</p>}
      {isOpen && !isMine && (
        <section aria-labelledby="take-heading">
          <h2 id="take-heading">Take the case</h2>
          {found.case.assignee === null ? (
            <button type="button" disabled={isSending} onClick={() => take(false)}>
              Take case
            </button>
          ) : (
            <button type="button" disabled={isSending} onClick={() => take(true)}>
              Take over from the current reviewer
            </button>
          )}
        </section>
      )}
      {isOpen && isMine && (
        <DecisionForm
          // A new form when the claim's state changes, as other decisions are then offered.
          key={found.claim.status}
          isAppeal={found.claim.status === APPEALED}
          evidence={found.evidence}
          isSending={isSending}
          onDecide={send}
        />
      )}
      {canAct && found.linkCandidates.length > 0 && (
        <LinkForm
          draftName={found.business.name}
          candidates={found.linkCandidates}
          isSending={isSending}
          onLink={(link) =>
            act(
              () => linkClaim(caseId, found.claim.version, link),
              "The claim was linked to the listing.",
            )
          }
        />
      )}
      {canAct && found.case.queue === "STANDARD" && (
        <EscalateForm
          isSending={isSending}
          onEscalate={(escalation) =>
            act(
              () => escalate(caseId, found.claim.version, escalation),
              "The case was escalated to the platform admins.",
            )
          }
        />
      )}
    </main>
  );
}

function CaseFacts({ found }: { found: VerificationCase }) {
  const { case: item, claim, claimant, business } = found;
  return (
    <dl>
      <dt>Queue</dt>
      <dd>{labelOf(QUEUE_LABELS, item.queue)}</dd>
      <dt>Status</dt>
      <dd>{labelOf(CASE_STATUS_LABELS, item.status)}</dd>
      <dt>Due</dt>
      <dd>
        {when(item.slaDueAt)}{" "}
        <SlaState state={item.slaState} label={labelOf(SLA_LABELS, item.slaState)} />
      </dd>
      {item.escalation !== null && (
        <>
          <dt>Escalated</dt>
          <dd>
            {when(item.escalation.at)}: {labelOf(ESCALATION_LABELS, item.escalation.reasonCode)}
          </dd>
        </>
      )}
      {item.linkedAt !== null && (
        <>
          <dt>Linked to this listing</dt>
          <dd>{when(item.linkedAt)}, from the claimant&apos;s own new business</dd>
        </>
      )}
      <dt>Taken by</dt>
      <dd>{item.assignee === null ? "No one" : item.assignee.isMe ? "You" : "Another reviewer"}</dd>
      <dt>Claim</dt>
      <dd>
        {labelOf(CLAIM_TYPE_LABELS, claim.claimType)}, submitted {when(claim.submittedAt)}
      </dd>
      <dt>Relationship to the business</dt>
      <dd>{plainOf(claim.relationship)}</dd>
      {claim.note !== null && (
        <>
          <dt>Claimant&apos;s note</dt>
          <dd>{claim.note}</dd>
        </>
      )}
      {claim.wordsDeletedAt && (
        <>
          <dt>Notes and messages</dt>
          <dd>Deleted on {when(claim.wordsDeletedAt)}, as their time was over</dd>
        </>
      )}
      <dt>Claimant</dt>
      <dd>
        {claimant.maskedPhone}, account {plainOf(claimant.accountStatus)} since{" "}
        {when(claimant.accountCreatedAt)},{" "}
        {countOf(claimant.otherClaims.length, "other claim", "other claims")}
      </dd>
      <dt>Listing</dt>
      <dd>
        {[business.verificationStatus, business.publicationStatus, business.managementStatus]
          .map(plainOf)
          .join(", ")}
        {business.isClaimantsDraft ? " (the claimant's own draft)" : ""}
        {". "}
        <Link href={staffBusinessPath(business.id)}>Open the business</Link>
      </dd>
    </dl>
  );
}

function Conflicts({ found }: { found: VerificationCase }) {
  if (found.conflicts.length === 0) return null;
  return (
    <section aria-labelledby="conflicts-heading">
      <h2 id="conflicts-heading">Rival claims</h2>
      <ul>
        {found.conflicts.map((rival) => (
          <li key={rival.claimId}>
            {rival.maskedPhone}, {plainOf(rival.status)}, submitted {when(rival.submittedAt)}
          </li>
        ))}
      </ul>
    </section>
  );
}

/** A text after what it belongs to; nothing once it is deleted (DEC-099). */
const textAfter = (text: string | null) => (text === null ? "" : `: ${text}`);

function History({ found }: { found: VerificationCase }) {
  const { moves, responses, appeals, staffNotes } = found.history;
  return (
    <section aria-labelledby="history-heading">
      <h2 id="history-heading">History</h2>
      <ol>
        {moves.map((move, index) => (
          <li key={index}>
            {when(move.at)}: {move.from === null ? "" : `${plainOf(move.from)} to `}
            {plainOf(move.to)}
            {move.reasonCode === null ? "" : ` (${move.reasonCode})`}
            {move.isByStaff ? ", by staff" : ""}
          </li>
        ))}
      </ol>
      {responses.map((response, index) => (
        <p key={index}>
          Claimant replied {when(response.at)} with{" "}
          {countOf(response.evidenceCount, "file", "files")}
          {textAfter(response.note)}
        </p>
      ))}
      {appeals.map((appeal, index) => (
        <p key={index}>
          Appeal {when(appeal.at)} ({plainOf(appeal.status)}){textAfter(appeal.reason)}
        </p>
      ))}
      {staffNotes.length > 0 && (
        <>
          <h3>Internal notes (staff only)</h3>
          <ul>
            {staffNotes.map((staffNote, index) => (
              <li key={index}>
                {when(staffNote.at)}
                {textAfter(staffNote.note)}
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}
