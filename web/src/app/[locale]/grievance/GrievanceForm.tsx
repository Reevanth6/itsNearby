"use client";

import { useEffect, useRef, useState, type FormEvent } from "react";
import { useSession } from "@/lib/auth";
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

type FieldErrors = Partial<Record<"category" | "description" | "contact", string>>;

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const PHONE_PATTERN = /^(?:\+?91)?[6-9]\d{9}$/;
/** The control to move focus to for each field's error, in the order the form shows them. */
const FIRST_CONTROL = {
  category: "grievance-category",
  description: "grievance-description",
  contact: "grievance-email",
} as const;

/** The same checks as the API's, so most mistakes show at once, on their own field. */
export function fieldErrorsOf(grievance: NewGrievance | null, isSignedIn: boolean): FieldErrors {
  const errors: FieldErrors = {};
  if (grievance === null) return { category: "Choose what your complaint is about." };
  const description = grievance.description.trim();
  if (description.length < MIN_DESCRIPTION_LENGTH || description.length > MAX_DESCRIPTION_LENGTH) {
    errors.description = `Describe the problem in ${MIN_DESCRIPTION_LENGTH} to ${MAX_DESCRIPTION_LENGTH} characters.`;
  }
  const email = grievance.contactEmail ?? "";
  const phone = (grievance.contactPhone ?? "").replace(/[\s()-]/g, "");
  if (email !== "" && !EMAIL_PATTERN.test(email)) errors.contact = "Enter a valid email address.";
  else if (phone !== "" && !PHONE_PATTERN.test(phone))
    errors.contact = "Enter a 10-digit Indian mobile number.";
  else if (!isSignedIn && email === "" && phone === "") {
    errors.contact = "Give an email or a mobile number so we can reply.";
  }
  return errors;
}

/** Ids a control is described by: its hint, then its error when it has one. */
function describedBy(...ids: (string | false)[]): string | undefined {
  const present = ids.filter((id): id is string => id !== false);
  return present.length === 0 ? undefined : present.join(" ");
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
  const [errors, setErrors] = useState<FieldErrors>({});
  const [problem, setProblem] = useState<string | null>(null);
  const [isBusy, setIsBusy] = useState(false);
  const [sent, setSent] = useState<{ receipt: GrievanceReceipt; hasContact: boolean } | null>(null);
  // One key per submitted body: a retry of the same one can't make a second ticket (API-03).
  const attempt = useRef<{ body: string; key: string } | null>(null);

  if (sent !== null) return <Receipt receipt={sent.receipt} hasContact={sent.hasContact} />;

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    // aria-disabled, not disabled, keeps focus on the button while it works (WCAG 2.4.3).
    if (isBusy) return;
    const grievance: NewGrievance | null =
      category === ""
        ? null
        : {
            category,
            description: description.trim(),
            ...(contactEmail.trim() === "" ? {} : { contactEmail: contactEmail.trim() }),
            ...(contactPhone.trim() === "" ? {} : { contactPhone: contactPhone.trim() }),
          };
    const found = fieldErrorsOf(grievance, isSignedIn);
    setErrors(found);
    setProblem(null);
    const firstInvalid = (Object.keys(FIRST_CONTROL) as (keyof FieldErrors)[]).find(
      (field) => found[field] !== undefined,
    );
    if (firstInvalid !== undefined) {
      // The error is read out with the control it is about (WCAG 3.3.1).
      document.getElementById(FIRST_CONTROL[firstInvalid])?.focus();
      return;
    }
    await send(grievance as NewGrievance); // no category is always an error above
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

  const contactError = errors.contact !== undefined && "grievance-contact-error";
  const written = `${description.length} of ${MAX_DESCRIPTION_LENGTH} characters.`;
  return (
    <form className="complaint-form" onSubmit={submit} noValidate aria-labelledby="raise-title">
      <h2 id="raise-title">Raise a grievance</h2>
      <div className="field">
        <label htmlFor="grievance-category">What is it about?</label>
        <select
          id="grievance-category"
          value={category}
          onChange={(event) => setCategory(event.target.value as GrievanceCategory | "")}
          aria-invalid={errors.category !== undefined}
          aria-describedby={describedBy(
            errors.category !== undefined && "grievance-category-error",
          )}
        >
          <option value="">Choose one</option>
          {GRIEVANCE_CATEGORIES.map((value) => (
            <option key={value} value={value}>
              {CATEGORY_LABELS[value]}
            </option>
          ))}
        </select>
        {errors.category === undefined ? null : (
          <p id="grievance-category-error">{errors.category}</p>
        )}
      </div>

      <div className="field">
        <label htmlFor="grievance-description">What happened?</label>
        <textarea
          id="grievance-description"
          value={description}
          onChange={(event) => setDescription(event.target.value)}
          maxLength={MAX_DESCRIPTION_LENGTH}
          rows={6}
          aria-invalid={errors.description !== undefined}
          aria-describedby={describedBy(
            "grievance-description-hint",
            errors.description !== undefined && "grievance-description-error",
          )}
        />
        <p id="grievance-description-hint" className="muted">
          Name the listing or page if there is one. {written}
        </p>
        {errors.description === undefined ? null : (
          <p id="grievance-description-error">{errors.description}</p>
        )}
      </div>

      <fieldset aria-describedby="grievance-contact-hint">
        <legend>How can we reply?</legend>
        <p id="grievance-contact-hint">
          {isSignedIn
            ? "We can reply through your account. You may also give an email or a mobile number."
            : "Give an email, a mobile number or both."}
        </p>
        <div className="field">
          <label htmlFor="grievance-email">Email</label>
          <input
            id="grievance-email"
            type="email"
            autoComplete="email"
            value={contactEmail}
            onChange={(event) => setContactEmail(event.target.value)}
            aria-invalid={errors.contact !== undefined}
            aria-describedby={describedBy(contactError)}
          />
        </div>
        <div className="field">
          <label htmlFor="grievance-phone">Mobile number</label>
          <input
            id="grievance-phone"
            type="tel"
            autoComplete="tel-national"
            inputMode="tel"
            value={contactPhone}
            onChange={(event) => setContactPhone(event.target.value)}
            aria-invalid={errors.contact !== undefined}
            aria-describedby={describedBy(contactError)}
          />
        </div>
        {errors.contact === undefined ? null : <p id="grievance-contact-error">{errors.contact}</p>}
      </fieldset>

      <button type="submit" aria-disabled={isBusy}>
        {isBusy ? "Sending…" : "Send"}
      </button>
      {problem === null ? null : <p role="alert">{problem}</p>}
    </form>
  );
}
