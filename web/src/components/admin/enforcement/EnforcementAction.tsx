"use client";

import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import {
  buyGrant,
  enforce,
  type EnforcementChange,
  type EnforcementReason,
  type EnforcementRefusal,
} from "@/lib/enforcement-api";
import type { FieldProblems } from "@/lib/field-problems";
import { randomId } from "@/lib/random-id";
import { StaffRefusalNotice } from "../StaffRefusalNotice";
import {
  FORM_COPY,
  MIN_PROOFS,
  OWNER_CONFIRMED,
  REASON_LABELS,
  REFUSAL_TEXT,
  RETRY_LABELS,
  actionCopy,
} from "./labels";
import { ProofChoices } from "./ProofChoices";
import { ReasonFields, whyProblems, type StaffWhy } from "./ReasonFields";
import { useKeptChange } from "./useKeptChange";
import { useOpener } from "./useOpener";

// One suspension, lock, or its undoing (ST-081 slice 3; design §2, §7; UX-AD-03): a button opens
// the form, which says what will happen before it asks for the reason, the note and a new code.

const CODE_LENGTH = 6;

type Props = {
  change: EnforcementChange;
  /** What it is about, for a button among others: "Suspend: Koramangala shop". */
  subject?: string;
  returnTo: string;
  onDone: (line: string) => void;
  onReload: () => void;
};

export function EnforcementAction(props: Props) {
  const { isOpen, opener, open, close, cancel } = useOpener();
  const copy = actionCopy(props.change);
  if (!isOpen) {
    return (
      <button
        ref={opener}
        type="button"
        className="enforcement-open"
        aria-label={props.subject === undefined ? undefined : `${copy.open}: ${props.subject}`}
        onClick={open}
      >
        {copy.open}
      </button>
    );
  }
  return (
    <ActionForm
      {...props}
      onCancel={(isUnknown) => {
        cancel();
        // The change may have been made: the page is read again rather than left as it was.
        if (isUnknown) props.onReload();
      }}
      onDone={(line) => {
        // Gone before the page is read again, so nothing can be sent twice.
        close();
        props.onDone(props.subject === undefined ? line : `${props.subject}: ${line}`);
      }}
    />
  );
}

type Typed = StaffWhy & { proofs: readonly string[]; code: string; isRetry: boolean };
type Sent = { reason: EnforcementReason; grant: string; idempotencyKey: string };

const problemsOf = ({ proofs, code, isRetry, ...why }: Typed): FieldProblems => ({
  ...whyProblems(why),
  ...(why.reasonCode === OWNER_CONFIRMED &&
    proofs.length < MIN_PROOFS && { proofs: FORM_COPY.fewProofs }),
  // A retry after a lost answer sends what was sent: its code is spent already.
  ...(!isRetry && code.length !== CODE_LENGTH && { code: FORM_COPY.noCode }),
});

function ActionForm(props: Props & { onCancel: (isUnknown: boolean) => void }) {
  const { change, subject, returnTo, onDone, onReload, onCancel } = props;
  const ids = useId();
  const copy = actionCopy(change);
  const [why, setWhy] = useState<StaffWhy>({ reasonCode: "", note: "" });
  const [proofs, setProofs] = useState<string[]>([]);
  const [code, setCode] = useState("");
  const { isSending, refusal, isRetry, send, clearRefusal } = useKeptChange<
    Sent,
    EnforcementRefusal
  >(
    (sent) => enforce(change, sent.reason, sent),
    () => onDone(copy.done),
  );
  const { form, problems, check } = useFieldProblems({ ...why, proofs, code, isRetry }, problemsOf);
  const heading = useRef<HTMLHeadingElement>(null);
  const codeField = useRef<HTMLInputElement>(null);
  useEffect(() => heading.current?.focus(), []);

  // After any refusal the code is spent, so it isn't offered again; the field takes the keyboard
  // when a new code is what is missing.
  useEffect(() => {
    if (refusal === null) return;
    setCode("");
    if (CODE_REFUSALS.has(refusal)) codeField.current?.focus();
  }, [refusal]);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (isSending || !check()) return;
    const reason = why.reasonCode === OWNER_CONFIRMED ? { ...why, proofs } : why;
    void send(async () => {
      const bought = await buyGrant(code);
      if (bought.status === "refused") return bought;
      return {
        status: "done",
        value: { reason, grant: bought.value, idempotencyKey: randomId() },
      };
    });
  }

  const isCodeRefused = refusal !== null && CODE_REFUSALS.has(refusal);
  return (
    <section className="enforcement-form" aria-labelledby={`${ids}-heading`}>
      <h3 id={`${ids}-heading`} ref={heading} tabIndex={-1}>
        {copy.heading}
        {subject !== undefined && `: ${subject}`}
      </h3>
      <p>{copy.consequence}</p>
      <form ref={form} onSubmit={submit} noValidate>
        <ReasonFields
          ids={ids}
          why={why}
          reasons={copy.reasons.map((reason) => [reason, REASON_LABELS[reason]] as const)}
          problems={problems}
          isLocked={isSending || isRetry}
          onChange={(next) => {
            setWhy(next);
            clearRefusal();
          }}
        >
          {why.reasonCode === OWNER_CONFIRMED && (
            <ProofChoices
              id={`${ids}-proofs`}
              chosen={proofs}
              isDisabled={isSending || isRetry}
              problem={problems.proofs}
              onChange={(next) => {
                setProofs(next);
                clearRefusal();
              }}
            />
          )}
        </ReasonFields>
        {!isRetry && (
          <FormField
            id={`${ids}-code`}
            label={FORM_COPY.code}
            hint={FORM_COPY.codeHint}
            problem={isCodeRefused ? REFUSAL_TEXT[refusal] : problems.code}
          >
            {(control) => (
              <input
                {...control}
                ref={codeField}
                value={code}
                inputMode="numeric"
                autoComplete="off"
                disabled={isSending}
                onChange={(event) => {
                  setCode(event.target.value.replace(/\D/g, "").slice(0, CODE_LENGTH));
                  clearRefusal();
                }}
              />
            )}
          </FormField>
        )}
        {refusal !== null && !isCodeRefused && (
          <StaffRefusalNotice
            refusal={refusal}
            returnTo={returnTo}
            texts={isRetry ? { ...REFUSAL_TEXT, unavailable: FORM_COPY.lost } : REFUSAL_TEXT}
            // "Try again" is the form's own button, which sends the same change again.
            retryLabels={RELOAD_REFUSALS.has(refusal) ? RETRY_LABELS : {}}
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

/** The refusals that a page read again answers. */
const RELOAD_REFUSALS: ReadonlySet<EnforcementRefusal> = new Set(["changed", "proofs-required"]);
