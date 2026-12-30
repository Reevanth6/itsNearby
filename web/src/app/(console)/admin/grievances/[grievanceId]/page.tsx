"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { GrievanceDecisionForm, RevealForm } from "@/components/admin/grievances/GrievanceForms";
import { GrievanceRefusalNotice } from "@/components/admin/grievances/GrievanceRefusalNotice";
import {
  DUE,
  GRIEVANCE_CATEGORY_LABELS,
  GRIEVANCE_REASON_LABELS,
  GRIEVANCE_SLA_LABELS,
  GRIEVANCE_STATUS_LABELS,
  GRIEVANCE_TARGET_LABELS,
} from "@/components/admin/grievances/labels";
import { SlaState } from "@/components/admin/SlaState";
import { labelOf } from "@/components/admin/verification/labels";
import { restoreSession, useSession } from "@/lib/auth";
import {
  acknowledgeGrievance,
  decideGrievance,
  readGrievance,
  revealContact,
  takeGrievance,
  type GrievanceContact,
  type GrievanceDecision,
  type GrievanceOutcome,
  type GrievanceRefusal,
  type StaffGrievance,
} from "@/lib/grievance-admin-api";
import { signInHref } from "@/lib/returnTo";

// One grievance for staff (ST-080 slice 3b; OPS-01.7, LEG-01): the ticket, its history, taking it,
// acknowledging it, revealing the contacts with a reason, and the decision. The API decides who may
// act; this page only shows what it answers.

const QUEUE_PATH = "/admin/grievances";
const OPEN_STATUSES: ReadonlySet<string> = new Set(["RECEIVED", "ACKNOWLEDGED", "IN_PROGRESS"]);

export default function GrievancePage() {
  const { grievanceId } = useParams<{ grievanceId: string }>();
  const session = useSession();
  const [loaded, setLoaded] = useState<GrievanceOutcome<StaffGrievance> | null>(null);
  const [actionRefusal, setActionRefusal] = useState<GrievanceRefusal | null>(null);
  const [contact, setContact] = useState<GrievanceContact | null>(null);
  const [isSending, setIsSending] = useState(false);
  const [saved, setSaved] = useState<string | null>(null);
  const [reloads, setReloads] = useState(0);
  // An answer for a ticket no longer open is dropped: its contacts must not show on another (S-7).
  const openTicket = useRef(grievanceId);

  useEffect(() => {
    void restoreSession();
  }, []);

  useEffect(() => {
    openTicket.current = grievanceId;
    setLoaded(null);
    setActionRefusal(null);
    setIsSending(false);
    setSaved(null);
    setContact(null);
  }, [grievanceId]);

  useEffect(() => {
    if (session.status !== "signed-in") return;
    let isCurrent = true;
    void readGrievance(grievanceId).then((next) => {
      if (!isCurrent) return;
      setLoaded(next);
      setActionRefusal(null);
    });
    return () => {
      isCurrent = false;
    };
  }, [session.status, grievanceId, reloads]);

  function reload() {
    setReloads((count) => count + 1);
  }

  const pagePath = `${QUEUE_PATH}/${grievanceId}`;
  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>Grievance</h1>
        <p>
          <Link href={signInHref("en", pagePath)}>Sign in</Link> to handle this ticket.
        </p>
      </main>
    );
  }
  if (loaded === null) return <main aria-busy="true">Loading the ticket…</main>;
  if (loaded.status === "refused") {
    return (
      <main>
        <h1>Grievance</h1>
        <GrievanceRefusalNotice refusal={loaded.refusal} returnTo={pagePath} onRetry={reload} />
        <p>
          <Link href={QUEUE_PATH}>Back to the queue</Link>
        </p>
      </main>
    );
  }

  const ticket = loaded.value;
  const { summary } = ticket;
  const holder = summary.assignedTo;
  const isMine = holder === session.user.id;
  const isOpen = OPEN_STATUSES.has(summary.status);
  const isHeldByOther = holder !== null && !isMine;
  const hasContact = ticket.maskedEmail !== null || ticket.maskedPhone !== null;

  async function act(call: () => Promise<GrievanceOutcome<StaffGrievance>>, done: string) {
    setIsSending(true);
    setActionRefusal(null);
    const outcome = await call();
    if (openTicket.current !== grievanceId) return;
    setIsSending(false);
    if (outcome.status === "refused") {
      setActionRefusal(outcome.refusal);
      return;
    }
    setSaved(done);
    reload();
  }

  async function reveal(reason: string) {
    setIsSending(true);
    setActionRefusal(null);
    const outcome = await revealContact(grievanceId, reason);
    if (openTicket.current !== grievanceId) return;
    setIsSending(false);
    if (outcome.status === "refused") setActionRefusal(outcome.refusal);
    else setContact(outcome.value);
  }

  function decide(decision: GrievanceDecision) {
    void act(
      () => decideGrievance(grievanceId, summary.version, decision),
      "The decision was saved.",
    );
  }

  return (
    <main>
      <p>
        <Link href={QUEUE_PATH}>Back to the queue</Link>
      </p>
      <h1>Ticket {summary.ticketNumber}</h1>
      <TicketFacts
        ticket={ticket}
        holderText={isMine ? "You" : isHeldByOther ? "Another staff member" : "No one"}
      />
      <History ticket={ticket} />
      {saved !== null && <p role="status">{saved}</p>}
      {actionRefusal !== null && (
        <GrievanceRefusalNotice refusal={actionRefusal} returnTo={pagePath} onRetry={reload} />
      )}
      {isOpen && !isMine && (
        <section aria-labelledby="take-heading">
          <h2 id="take-heading">Take the ticket</h2>
          <button
            type="button"
            aria-disabled={isSending}
            onClick={() =>
              !isSending &&
              void act(
                () => takeGrievance(grievanceId, summary.version, isHeldByOther),
                "The ticket is yours.",
              )
            }
          >
            {isHeldByOther ? "Take over from the current holder" : "Take ticket"}
          </button>
        </section>
      )}
      {summary.status === "RECEIVED" && !isHeldByOther && (
        <button
          type="button"
          aria-disabled={isSending}
          onClick={() =>
            !isSending &&
            void act(
              () => acknowledgeGrievance(grievanceId, summary.version),
              "The ticket was acknowledged.",
            )
          }
        >
          Acknowledge
        </button>
      )}
      {hasContact && !ticket.isPersonalDataRemoved && isMine && (
        <RevealForm
          isSending={isSending}
          contact={contact}
          onReveal={(reason) => void reveal(reason)}
        />
      )}
      {isOpen && !isHeldByOther && (
        <GrievanceDecisionForm isSending={isSending} onDecide={decide} />
      )}
    </main>
  );
}

function when(value: string): string {
  return DUE.format(new Date(value));
}

function TicketFacts({ ticket, holderText }: { ticket: StaffGrievance; holderText: string }) {
  const { summary } = ticket;
  return (
    <dl>
      <dt>Status</dt>
      <dd>{labelOf(GRIEVANCE_STATUS_LABELS, summary.status)}</dd>
      <dt>Category</dt>
      <dd>{labelOf(GRIEVANCE_CATEGORY_LABELS, summary.category)}</dd>
      <dt>Raised</dt>
      <dd>
        {when(summary.createdAt)}
        {ticket.isRaisedBySignedInUser ? ", by a signed-in user" : ", by a guest"}
      </dd>
      {summary.acknowledgeSla !== null && (
        <>
          <dt>Acknowledge by</dt>
          <dd>
            {when(summary.acknowledgeBy)}{" "}
            <SlaState
              state={summary.acknowledgeSla}
              label={GRIEVANCE_SLA_LABELS[summary.acknowledgeSla]}
            />
          </dd>
        </>
      )}
      <dt>Resolve by</dt>
      <dd>
        {when(summary.resolveBy)}{" "}
        <SlaState state={summary.resolveSla} label={GRIEVANCE_SLA_LABELS[summary.resolveSla]} />
      </dd>
      <dt>Taken by</dt>
      <dd>{holderText}</dd>
      {ticket.targetType !== null && (
        <>
          <dt>About</dt>
          <dd>
            {labelOf(GRIEVANCE_TARGET_LABELS, ticket.targetType)} {ticket.targetId}
          </dd>
        </>
      )}
      <dt>Complaint</dt>
      <dd>
        {ticket.isPersonalDataRemoved ? "Deleted under the retention rules" : ticket.description}
      </dd>
      <dt>Contact</dt>
      <dd>
        {[ticket.maskedEmail, ticket.maskedPhone].filter((value) => value !== null).join(", ") ||
          "None given"}
      </dd>
      {ticket.reasonCode !== null && (
        <>
          <dt>Decision</dt>
          <dd>
            {labelOf(GRIEVANCE_REASON_LABELS, ticket.reasonCode)}
            {ticket.outcomeNote === null ? "" : `: ${ticket.outcomeNote}`}
          </dd>
        </>
      )}
      {ticket.linkedModerationCaseId !== null && (
        <>
          <dt>Moderation case</dt>
          <dd>{ticket.linkedModerationCaseId}</dd>
        </>
      )}
    </dl>
  );
}

function History({ ticket }: { ticket: StaffGrievance }) {
  return (
    <section aria-labelledby="history-heading">
      <h2 id="history-heading">History</h2>
      <ol>
        {ticket.history.map((move, index) => (
          <li key={index}>
            {when(move.at)}:{" "}
            {move.fromStatus === null
              ? ""
              : `${labelOf(GRIEVANCE_STATUS_LABELS, move.fromStatus)} to `}
            {labelOf(GRIEVANCE_STATUS_LABELS, move.toStatus)}
            {move.actorUserId === null ? "" : ", by staff"}
          </li>
        ))}
      </ol>
    </section>
  );
}
