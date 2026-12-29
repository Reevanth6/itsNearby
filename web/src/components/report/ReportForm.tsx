"use client";

import Link from "next/link";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { FieldError } from "@/components/FieldError";
import { ForOnePerson } from "@/components/ForOnePerson";
import { useFieldProblems } from "@/components/use-field-problems";
import type { FieldProblems } from "@/lib/field-problems";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import {
  FRAUD,
  isStaffOnly,
  MAX_DETAILS,
  MIN_DETAILS,
  sendReport,
  type ReportAnswer,
  type ReportReason,
} from "@/lib/report";
import "./report.css";

// SCR-MC-11, the part R0 needs (ST-071 design §1, DEC-093): choose what is wrong, add words if they
// help, send. Two taps, so that nobody reports a shop by mistake.

export type ReportChoice = { reason: ReportReason; label: string };

type ReportFormProps = {
  locale: Locale;
  target: { branchId: string; offerId?: string };
  choices: readonly ReportChoice[];
  /** Whether someone at the shop can answer; if not, only staff hear of it. */
  canShopAnswer: boolean;
  /** What the report is about, in a line under the title. */
  about: string;
  /** The page it came from, to go back to. */
  back: { href: string; name: string };
};

type Sent = { reason: ReportReason; isShopAsked: boolean };
type Typed = { reason: ReportReason | null; details: string };

/** What the report lacks, as the words to say it with. */
function problemsOf({ reason, details }: Typed): FieldProblems<CopyKey> {
  if (reason === null) return { reason: "report.choose" };
  const isShort = isStaffOnly(reason) && details.trim().length < MIN_DETAILS;
  return isShort ? { details: "report.details.short" } : {};
}

export function ReportForm(props: ReportFormProps) {
  return (
    <ForOnePerson>
      <Report {...props} />
    </ForOnePerson>
  );
}

function Report(props: ReportFormProps) {
  const { locale, target, choices, back } = props;
  const [reason, setReason] = useState<ReportReason | null>(null);
  const [details, setDetails] = useState("");
  const { form, problems, check } = useFieldProblems({ reason, details }, problemsOf);
  const [refusal, setRefusal] = useState<string | null>(null);
  const [isSending, setSending] = useState(false);
  const [sent, setSent] = useState<Sent | null>(null);

  if (sent !== null) return <Thanks locale={locale} sent={sent} back={back} />;

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    // aria-disabled, not disabled, keeps the focus on the button while it works (WCAG 2.4.3).
    if (isSending) return;
    setRefusal(null);
    if (!check() || reason === null) return;
    const text = details.trim();
    setSending(true);
    const answer = await sendReport({ ...target, reason, ...(text !== "" && { details: text }) });
    setSending(false);
    if (answer.status === "taken") setSent({ reason, isShopAsked: answer.isShopAsked });
    else setRefusal(refusalText(locale, answer));
  }

  const wrong = {
    "aria-invalid": problems.reason !== undefined,
    "aria-describedby": problems.reason && "report-problem",
  };
  return (
    <form ref={form} onSubmit={submit} noValidate className="report-form">
      <h1 id="report-title">{t(locale, "report.title")}</h1>
      <p className="muted">
        <bdi>{props.about}</bdi>
      </p>
      <fieldset aria-labelledby="report-title">
        {choices.map((choice) => (
          <div key={choice.reason}>
            <label>
              <input
                type="radio"
                name="reason"
                value={choice.reason}
                checked={reason === choice.reason}
                onChange={() => setReason(choice.reason)}
                {...wrong}
              />
              {choice.label}
            </label>
            {reason === choice.reason && (
              <Words
                locale={locale}
                reason={reason}
                value={details}
                onChange={setDetails}
                isTooShort={problems.details !== undefined}
              />
            )}
          </div>
        ))}
        {problems.reason !== undefined && (
          <FieldError id="report-problem">{t(locale, problems.reason)}</FieldError>
        )}
      </fieldset>
      {reason !== null && (
        <p className="report-private">
          {t(
            locale,
            isStaffOnly(reason) || !props.canShopAnswer ? "report.private.staff" : "report.private",
          )}
        </p>
      )}
      <div className="report-actions">
        <button type="submit" className="primary" aria-disabled={isSending}>
          {t(locale, isSending ? "report.sending" : "report.send")}
        </button>
        <Link href={back.href} className="action">
          {t(locale, "report.cancel")}
        </Link>
      </div>
      {refusal !== null && <p role="alert">{refusal}</p>}
      <p className="muted">
        {t(locale, "report.grievance")} {/* English only in R0 (DEC-047 Q1), as the legal pages. */}
        <Link href="/en/grievance" hrefLang="en">
          {t(locale, "report.grievance.link")}
        </Link>
      </p>
    </form>
  );
}

type WordsProps = {
  locale: Locale;
  reason: ReportReason;
  value: string;
  onChange: (value: string) => void;
  isTooShort: boolean;
};

/** The words that go with a choice, under it. What was written stays when another is chosen. */
function Words({ locale, reason, value, onChange, isTooShort }: WordsProps) {
  const isPhone = reason === "WRONG_PHONE";
  return (
    <div className="report-words">
      <label htmlFor="report-details">{t(locale, labelOf(reason))}</label>
      <p id="report-details-hint" className="muted">
        {t(locale, isPhone ? "report.details.phoneHint" : "report.details.hint")}
      </p>
      <textarea
        id="report-details"
        rows={isPhone ? 1 : 3}
        maxLength={MAX_DETAILS}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        aria-required={isStaffOnly(reason)}
        aria-invalid={isTooShort}
        aria-describedby={isTooShort ? "report-details-hint report-problem" : "report-details-hint"}
      />
      {isTooShort && (
        <FieldError id="report-problem">
          {format(t(locale, "report.details.short"), { min: MIN_DETAILS, max: MAX_DETAILS })}
        </FieldError>
      )}
    </div>
  );
}

function labelOf(reason: ReportReason): CopyKey {
  if (isStaffOnly(reason)) return "report.details.needed";
  return reason === "PERMANENTLY_CLOSED" || reason === "WRONG_STOCK"
    ? "report.details.help"
    : "report.details";
}

function refusalText(locale: Locale, answer: Exclude<ReportAnswer, { status: "taken" }>): string {
  switch (answer.status) {
    case "gone":
      return t(locale, "report.gone");
    case "limited":
      return t(locale, "report.limited");
    case "offline":
      return t(locale, "err.NETWORK");
    case "failed":
      return t(locale, "err.GENERIC");
  }
}

/** What happens next. The form, and the button that had the focus, are gone: it takes the focus. */
function Thanks(props: { locale: Locale; sent: Sent; back: ReportFormProps["back"] }) {
  const { locale, sent, back } = props;
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), []);
  // A possible fraud: the shop isn't told, whoever manages it.
  const [what, next]: [CopyKey, CopyKey] =
    sent.isShopAsked && sent.reason !== FRAUD && sent.reason !== "OTHER"
      ? [`report.asked.${sent.reason}`, "report.asked.next"]
      : ["report.staff", "report.staff.next"];
  return (
    <section className="report-form" aria-labelledby="report-thanks">
      <h1 id="report-thanks" ref={heading} tabIndex={-1}>
        {t(locale, "report.thanks")}
      </h1>
      <div className="report-card">
        <p>
          <strong>{t(locale, what)}</strong>
        </p>
        <p className="muted">{t(locale, next)}</p>
      </div>
      <Link href={back.href} className="action">
        {format(t(locale, "report.back"), { name: back.name })}
      </Link>
    </section>
  );
}
