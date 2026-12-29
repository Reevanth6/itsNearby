"use client";

import { useEffect, useRef, useState, type FormEvent } from "react";
import { FieldError } from "@/components/FieldError";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import { useSession } from "@/lib/auth";
import type { FieldProblems } from "@/lib/field-problems";
import {
  GRIEVANCE_CATEGORIES,
  MAX_DESCRIPTION_LENGTH,
  MIN_DESCRIPTION_LENGTH,
  raiseGrievance,
  type GrievanceCategory,
  type GrievanceReceipt,
  type NewGrievance,
} from "@/lib/grievance-api";
import { randomId } from "@/lib/random-id";
import { CATEGORY_LABELS, formatDue, problemText } from "./grievance-copy";

type Typed = {
  category: GrievanceCategory | "";
  description: string;
  contactEmail: string;
  contactPhone: string;
  isSignedIn: boolean;
};

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const PHONE_PATTERN = /^(?:\+?91)?[6-9]\d{9}$/;

/** The same checks as the API's, so every mistake shows at once, at its own field. */
export function problemsOf(typed: Typed): FieldProblems {
  const problems: FieldProblems = {};
  if (typed.category === "") problems.category = "Choose what your complaint is about.";
  const { length } = typed.description.trim();
  if (length < MIN_DESCRIPTION_LENGTH || length > MAX_DESCRIPTION_LENGTH) {
    problems.description =
      `Describe the problem in ${MIN_DESCRIPTION_LENGTH} to ` +
      `${MAX_DESCRIPTION_LENGTH} characters.`;
  }
  const email = typed.contactEmail.trim();
  const phone = typed.contactPhone.replace(/[\s()-]/g, "");
  if (email !== "" && !EMAIL_PATTERN.test(email)) problems.email = "Enter a valid email address.";
  if (phone !== "" && !PHONE_PATTERN.test(phone))
    problems.phone = "Enter a 10-digit Indian mobile number.";
  if (!typed.isSignedIn && email === "" && phone === "")
    problems.contact = "Give an email or a mobile number so we can reply.";
  return problems;
}

function Receipt({ receipt, hasContact }: { receipt: GrievanceReceipt; hasContact: boolean }) {
  const heading = useRef<HTMLHeadingElement>(null);
  // The form, and the button that had focus, are gone: the receipt takes focus (WCAG 2.4.3).
  useEffect(() => heading.current?.focus(), []);
  return (
    <section aria-labelledby="receipt-title">
      <h2 id="receipt-title" ref={heading} tabIndex={-1}>
        We have your complaint
      </h2>
      <p>
        Your ticket number is <strong>{receipt.ticketNumber}</strong>.{" "}
        {hasContact
          ? "Keep it: you need it, with the email or mobile number you gave, to check your ticket."
          : "Keep it: you need it to check your ticket while signed in to this account."}
      </p>
      <ul>
        <li>We acknowledge it by {formatDue(receipt.acknowledgeBy)}.</li>
        <li>We aim to resolve it by {formatDue(receipt.resolveBy)}.</li>
      </ul>
    </section>
  );
}

/** SCR-WC legal: the grievance form (LEG-01, API-70.12); guests and signed-in users alike. */
export function GrievanceForm() {
  const session = useSession();
  const isSignedIn = session.status === "signed-in";
  const [category, setCategory] = useState<GrievanceCategory | "">("");
  const [description, setDescription] = useState("");
  const [contactEmail, setContactEmail] = useState("");
  const [contactPhone, setContactPhone] = useState("");
  const { form, problems, check } = useFieldProblems(
    { category, description, contactEmail, contactPhone, isSignedIn },
    problemsOf,
  );
  const [problem, setProblem] = useState<string | null>(null);
  const [isBusy, setIsBusy] = useState(false);
  const [sent, setSent] = useState<{ receipt: GrievanceReceipt; hasContact: boolean } | null>(null);
  // One key per submitted body: the same person's retry of it can't make a second ticket (API-03).
  // Sent as a guest and again once signed in, it can: the API keeps the two apart, and staff close
  // one as a duplicate (BUG-052, security review S-2).
  const attempt = useRef<{ body: string; key: string } | null>(null);

  if (sent !== null) return <Receipt receipt={sent.receipt} hasContact={sent.hasContact} />;

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    // aria-disabled, not disabled, keeps focus on the button while it works (WCAG 2.4.3).
    if (isBusy) return;
    setProblem(null);
    if (!check() || category === "") return;
    await send({
      category,
      description: description.trim(),
      ...(contactEmail.trim() === "" ? {} : { contactEmail: contactEmail.trim() }),
      ...(contactPhone.trim() === "" ? {} : { contactPhone: contactPhone.trim() }),
    });
  }

  async function send(grievance: NewGrievance) {
    const body = JSON.stringify(grievance);
    if (attempt.current?.body !== body) attempt.current = { body, key: randomId() };
    setIsBusy(true);
    try {
      const receipt = await raiseGrievance(grievance, attempt.current.key);
      // From the body that was sent, not the fields, which could change after it went.
      setSent({
        receipt,
        hasContact: grievance.contactEmail !== undefined || grievance.contactPhone !== undefined,
      });
    } catch (error) {
      setProblem(problemText(error, "Something went wrong. Please try again."));
    } finally {
      setIsBusy(false);
    }
  }

  // With neither given, both boxes are named by the group's message.
  const noContact = problems.contact !== undefined && {
    "aria-invalid": true,
    "aria-describedby": "grievance-contact-error",
  };
  const written = `${description.length} of ${MAX_DESCRIPTION_LENGTH} characters.`;
  return (
    <form
      ref={form}
      className="complaint-form"
      onSubmit={submit}
      noValidate
      aria-labelledby="raise-title"
    >
      <h2 id="raise-title">Raise a grievance</h2>
      <FormField id="grievance-category" label="What is it about?" problem={problems.category}>
        {(control) => (
          <select
            {...control}
            value={category}
            onChange={(event) => setCategory(event.target.value as GrievanceCategory | "")}
          >
            <option value="">Choose one</option>
            {GRIEVANCE_CATEGORIES.map((value) => (
              <option key={value} value={value}>
                {CATEGORY_LABELS[value]}
              </option>
            ))}
          </select>
        )}
      </FormField>

      <FormField
        id="grievance-description"
        label="What happened?"
        hint={`Name the listing or page if there is one. ${written}`}
        problem={problems.description}
      >
        {(control) => (
          <textarea
            {...control}
            value={description}
            onChange={(event) => setDescription(event.target.value)}
            maxLength={MAX_DESCRIPTION_LENGTH}
            rows={6}
          />
        )}
      </FormField>

      <fieldset aria-describedby="grievance-contact-hint">
        <legend>How can we reply?</legend>
        <p id="grievance-contact-hint">
          {isSignedIn
            ? "We can reply through your account. You may also give an email or a mobile number."
            : "Give an email, a mobile number or both."}
        </p>
        <FormField id="grievance-email" label="Email" problem={problems.email}>
          {(control) => (
            <input
              {...control}
              {...noContact}
              type="email"
              autoComplete="email"
              value={contactEmail}
              onChange={(event) => setContactEmail(event.target.value)}
            />
          )}
        </FormField>
        <FormField id="grievance-phone" label="Mobile number" problem={problems.phone}>
          {(control) => (
            <input
              {...control}
              {...noContact}
              type="tel"
              autoComplete="tel-national"
              inputMode="tel"
              value={contactPhone}
              onChange={(event) => setContactPhone(event.target.value)}
            />
          )}
        </FormField>
        <FieldError id="grievance-contact-error">{problems.contact}</FieldError>
      </fieldset>

      <button type="submit" aria-disabled={isBusy}>
        {isBusy ? "Sending…" : "Send"}
      </button>
      {problem === null ? null : <p role="alert">{problem}</p>}
    </form>
  );
}
