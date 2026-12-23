"use client";

import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import {
  buyGrant,
  enforce,
  type EnforcementChange,
  type EnforcementReason,
  type EnforcementRefusal,
} from "@/lib/enforcement-api";
import { randomId } from "@/lib/random-id";
import { StaffRefusalNotice } from "../StaffRefusalNotice";
import { FORM_COPY, REASON_LABELS, REFUSAL_TEXT, RETRY_LABELS, actionCopy } from "./labels";

// One suspension, lock, or its undoing (ST-081 slice 3; design §2, §7; UX-AD-03): a button opens
// the form, which says what will happen before it asks for the reason, the note and a new code.

const MIN_NOTE = 10;
const MAX_NOTE = 1000;
const CODE_LENGTH = 6;

type Field = "reason" | "note" | "code";
type Problem = { field: Field; text: string };

type Props = {
  change: EnforcementChange;
  /** What it is about, for a button among others: "Suspend: Koramangala shop". */
  subject?: string;
  returnTo: string;
  onDone: (line: string) => void;
  onReload: () => void;
};

export function EnforcementAction(props: Props) {
  const [isOpen, setIsOpen] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);
  const isCancelled = useRef(false);
  const copy = actionCopy(props.change);

  // Cancel puts the keyboard back on the button that opened the form (WCAG 2.4.3). A change that is
  // done doesn't: the page's own line about it takes the keyboard.
  useEffect(() => {
    if (!isOpen && isCancelled.current) opener.current?.focus();
    isCancelled.current = false;
  }, [isOpen]);

  if (!isOpen) {
    return (
      <button
        ref={opener}
        type="button"
        className="enforcement-open"
        aria-label={props.subject === undefined ? undefined : `${copy.open}: ${props.subject}`}
        onClick={() => setIsOpen(true)}
      >
        {copy.open}
      </button>
    );
  }
  return (
    <ActionForm
      {...props}
      onCancel={(isUnknown) => {
        isCancelled.current = true;
        setIsOpen(false);
        // The change may have been made: the page is read again rather than left as it was.
        if (isUnknown) props.onReload();
      }}
      onDone={(line) => {
        // Gone before the page is read again, so nothing can be sent twice.
        setIsOpen(false);
        props.onDone(props.subject === undefined ? line : `${props.subject}: ${line}`);
      }}
    />
  );
}

function ActionForm(props: Props & { onCancel: (isUnknown: boolean) => void }) {
  const { change, subject, returnTo, onDone, onReload, onCancel } = props;
  const ids = useId();
  const copy = actionCopy(change);
  const [reasonCode, setReasonCode] = useState("");
  const [note, setNote] = useState("");
  const [code, setCode] = useState("");
  const [problem, setProblem] = useState<Problem | null>(null);
  const { isSending, refusal, isRetry, send, clearRefusal } = useEnforcement(change, () =>
    onDone(copy.done),
  );
  const heading = useRef<HTMLHeadingElement>(null);
  const reasonField = useRef<HTMLSelectElement>(null);
  const noteField = useRef<HTMLTextAreaElement>(null);
  const codeField = useRef<HTMLInputElement>(null);
  useEffect(() => heading.current?.focus(), []);

  // After any refusal the code is spent, so it isn't offered again; the field takes the keyboard
  // when a new code is what is missing.
  useEffect(() => {
    if (refusal === null) return;
    setCode("");
    if (CODE_REFUSALS.has(refusal)) codeField.current?.focus();
  }, [refusal]);

  function refuse(next: Problem, field: HTMLElement | null) {
    setProblem(next);
    field?.focus();
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (isSending) return;
    if (reasonCode === "") {
      return refuse({ field: "reason", text: FORM_COPY.noReason }, reasonField.current);
    }
    if (note.trim().length < MIN_NOTE) {
      return refuse({ field: "note", text: FORM_COPY.shortNote }, noteField.current);
    }
    // A retry after a lost answer sends what was sent: its code is spent already.
    if (!isRetry && code.length !== CODE_LENGTH) {
      return refuse({ field: "code", text: FORM_COPY.noCode }, codeField.current);
    }
    setProblem(null);
    void send({ reasonCode, note }, code);
  }

  function changed() {
    setProblem(null);
    clearRefusal();
  }

  const described = (field: Field, hint?: string) => {
    const isWrong = problem?.field === field;
    const by = [hint, isWrong ? `${ids}-problem` : undefined].filter(Boolean).join(" ");
    return { "aria-invalid": isWrong, "aria-describedby": by === "" ? undefined : by };
  };
  const isLocked = isSending || isRetry;
  return (
    <section className="enforcement-form" aria-labelledby={`${ids}-heading`}>
      <h3 id={`${ids}-heading`} ref={heading} tabIndex={-1}>
        {copy.heading}
        {subject !== undefined && `: ${subject}`}
      </h3>
      <p>{copy.consequence}</p>
      <form onSubmit={submit} noValidate>
        <label>
          {FORM_COPY.reason}
          <select
            ref={reasonField}
            value={reasonCode}
            disabled={isLocked}
            onChange={(event) => {
              setReasonCode(event.target.value);
              changed();
            }}
            {...described("reason")}
          >
            <option value="">{FORM_COPY.chooseReason}</option>
            {copy.reasons.map((reason) => (
              <option key={reason} value={reason}>
                {REASON_LABELS[reason]}
              </option>
            ))}
          </select>
        </label>
        <label>
          {FORM_COPY.note}
          <textarea
            ref={noteField}
            value={note}
            maxLength={MAX_NOTE}
            disabled={isLocked}
            onChange={(event) => {
              setNote(event.target.value);
              changed();
            }}
            {...described("note", `${ids}-note-hint`)}
          />
        </label>
        <p id={`${ids}-note-hint`} className="muted">
          {FORM_COPY.noteHint}
        </p>
        {!isRetry && (
          <>
            <label>
              {FORM_COPY.code}
              <input
                ref={codeField}
                value={code}
                inputMode="numeric"
                autoComplete="off"
                disabled={isSending}
                onChange={(event) => {
                  setCode(event.target.value.replace(/\D/g, "").slice(0, CODE_LENGTH));
                  changed();
                }}
                {...described("code", `${ids}-code-hint`)}
              />
            </label>
            <p id={`${ids}-code-hint`} className="muted">
              {FORM_COPY.codeHint}
            </p>
          </>
        )}
        {problem !== null && (
          <p id={`${ids}-problem`} role="alert">
            {problem.text}
          </p>
        )}
        {refusal !== null && (
          <StaffRefusalNotice
            refusal={refusal}
            returnTo={returnTo}
            texts={isRetry ? { ...REFUSAL_TEXT, unavailable: FORM_COPY.lost } : REFUSAL_TEXT}
            // "Try again" is the form's own button, which sends the same change again.
            retryLabels={refusal === "changed" ? RETRY_LABELS : {}}
            onRetry={() => {
              clearRefusal();
              onReload();
            }}
          />
        )}
        {/* Not `disabled`: that would drop the keyboard while it sends (WCAG 2.4.3). */}
        <button type="submit" aria-disabled={isSending}>
          {isSending ? FORM_COPY.saving : isRetry ? RETRY_LABELS.unavailable : copy.confirm}
        </button>{" "}
        <button type="button" disabled={isSending} onClick={() => onCancel(isRetry)}>
          {FORM_COPY.cancel}
        </button>
      </form>
    </section>
  );
}

/** The refusals a new code answers. */
const CODE_REFUSALS: ReadonlySet<EnforcementRefusal> = new Set(["code-invalid", "code-again"]);

type Sent = { reason: EnforcementReason; grant: string; idempotencyKey: string };

/**
 * Buys a grant with the code, then spends it. When the change's answer is lost, the grant may be
 * spent and the change made: the same change, key and grant are kept, so "Try again" replays the
 * stored answer instead of failing on a used code (API-03).
 */
function useEnforcement(change: EnforcementChange, onDone: () => void) {
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<EnforcementRefusal | null>(null);
  const [kept, setKept] = useState<Sent | null>(null);
  const isMounted = useRef(true);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);

  async function send(reason: EnforcementReason, code: string) {
    setIsSending(true);
    setRefusal(null);
    let sent = kept;
    if (sent === null) {
      const bought = await buyGrant(code);
      if (!isMounted.current) return;
      if (bought.status === "refused") return refuse(bought.refusal, null);
      sent = { reason, grant: bought.value, idempotencyKey: randomId() };
    }
    const outcome = await enforce(change, sent.reason, sent);
    if (!isMounted.current) return;
    if (outcome.status === "refused") {
      return refuse(outcome.refusal, outcome.refusal === "unavailable" ? sent : null);
    }
    setIsSending(false);
    onDone();
  }

  function refuse(next: EnforcementRefusal, keep: Sent | null) {
    setIsSending(false);
    setRefusal(next);
    setKept(keep);
  }

  return {
    isSending,
    refusal,
    isRetry: kept !== null,
    send,
    clearRefusal: () => setRefusal(null),
  };
}
