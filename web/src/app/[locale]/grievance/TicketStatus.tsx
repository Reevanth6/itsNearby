"use client";

import Link from "next/link";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import { useSession } from "@/lib/auth";
import type { FieldProblems } from "@/lib/field-problems";
import { checkGrievance, type GrievanceStatus } from "@/lib/grievance-api";
import { CATEGORY_LABELS, STATUS_LABELS, formatDue, lookupProblemText } from "./grievance-copy";

// One message for every miss (S-2): it must not tell a wrong number from a wrong contact.
const NOT_FOUND =
  "We couldn't find a ticket with that number and contact. Check both and try again.";
const NUMBER_MISSING = "Enter your ticket number.";
const CONTACT_MISSING = "Enter the email or mobile number you gave.";

type Typed = { ticketNumber: string; contact: string; isSignedIn: boolean };

const problemsOf = ({ ticketNumber, contact, isSignedIn }: Typed): FieldProblems => ({
  ...(ticketNumber.trim() === "" && { ticketNumber: NUMBER_MISSING }),
  ...(!isSignedIn && contact.trim() === "" && { contact: CONTACT_MISSING }),
});

function StatusOf({ ticket }: { ticket: GrievanceStatus }) {
  const heading = useRef<HTMLHeadingElement>(null);
  // The answer takes focus, so it is read out where it appears (WCAG 2.4.3, 4.1.3).
  useEffect(() => heading.current?.focus(), []);
  const isDecided = ticket.status === "RESOLVED" || ticket.status === "REJECTED";
  return (
    <section aria-labelledby="ticket-title">
      <h3 id="ticket-title" ref={heading} tabIndex={-1}>
        Ticket {ticket.ticketNumber}
      </h3>
      <dl>
        <dt>Status</dt>
        <dd>{STATUS_LABELS[ticket.status] ?? ticket.status}</dd>
        <dt>About</dt>
        <dd>
          {CATEGORY_LABELS[ticket.category as keyof typeof CATEGORY_LABELS] ?? ticket.category}
        </dd>
        {isDecided ? null : (
          <>
            <dt>Answer due by</dt>
            <dd>{formatDue(ticket.resolveBy)}</dd>
          </>
        )}
      </dl>
      {isDecided ? (
        <p>
          If you disagree with the outcome, contact the{" "}
          <Link href="/en/legal/grievance-officer">Grievance Officer</Link>.
        </p>
      ) : null}
    </section>
  );
}

/**
 * Check a ticket (LEG-01): the number and the email or mobile number given with it. A signed-in
 * user who raised it needs only the number (design §10).
 */
export function TicketStatus() {
  const isSignedIn = useSession().status === "signed-in";
  const [ticketNumber, setTicketNumber] = useState("");
  const [contact, setContact] = useState("");
  const { form, problems, check } = useFieldProblems(
    { ticketNumber, contact, isSignedIn },
    problemsOf,
  );
  const [ticket, setTicket] = useState<GrievanceStatus | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [isBusy, setIsBusy] = useState(false);

  async function lookUp(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (isBusy) return;
    setTicket(null);
    setProblem(null);
    if (!check()) return;
    setIsBusy(true);
    try {
      setTicket(await checkGrievance(ticketNumber, contact));
    } catch (error) {
      setProblem(lookupProblemText(error, NOT_FOUND));
    } finally {
      setIsBusy(false);
    }
  }

  return (
    <>
      <form
        ref={form}
        className="complaint-form"
        onSubmit={lookUp}
        noValidate
        aria-labelledby="check-title"
      >
        {/* The Android Legal screen links to #check-title (mobile legal_screen.dart): keep the id. */}
        <h2 id="check-title">Check a ticket</h2>
        <FormField id="ticket-number" label="Ticket number" problem={problems.ticketNumber}>
          {(control) => (
            <input
              {...control}
              autoComplete="off"
              autoCapitalize="characters"
              placeholder="GRV-…"
              value={ticketNumber}
              onChange={(event) => setTicketNumber(event.target.value)}
            />
          )}
        </FormField>
        <FormField
          id="ticket-contact"
          label={`Email or mobile number you gave${isSignedIn ? " (optional)" : ""}`}
          problem={problems.contact}
        >
          {(control) => (
            <input
              {...control}
              autoComplete="off"
              value={contact}
              onChange={(event) => setContact(event.target.value)}
            />
          )}
        </FormField>
        <button type="submit" aria-disabled={isBusy}>
          {isBusy ? "Checking…" : "Check"}
        </button>
        {problem === null ? null : <p role="alert">{problem}</p>}
      </form>
      {ticket === null ? null : <StatusOf ticket={ticket} />}
    </>
  );
}
