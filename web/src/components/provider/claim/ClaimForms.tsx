"use client";

import { useEffect, useId, useRef, useState } from "react";
import { FieldError } from "@/components/FieldError";
import { useFocusOnRefusal } from "@/components/use-focus-on-refusal";
import {
  appealClaim,
  respondToClaim,
  submitClaim,
  withdrawClaim,
  type Claim,
  type ClaimsOutcome,
} from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import { ConfirmSheet } from "../ConfirmSheet";
import { describedBy } from "../described-by";
import { namedLine } from "../named-line";
import { useProviderLocale } from "../ProviderLocale";
import { useIsOnline } from "../useIsOnline";
import { appealFileIds, missingEvidence, roundFiles } from "./claim-text";
import { ClaimsRefusalLine } from "./ClaimsRefusalLine";
import { useAttemptKey, useClaimAction } from "./useClaimAction";

// The claim's actions (ST-053 slice f; design §27.1, §28.3 U37, U39, U41; S-38): submit, reply,
// appeal, withdraw. Each is one call at a time; a refusal keeps what was typed.

type Props = { claim: Claim; onActed: (next: Claim) => void; onReload: () => void };

/** An action that sends the claim's files waits while one is added or removed (W-UX8). */
type SendingProps = Props & { isFilesBusy: boolean };

const REPLY_MAX = 1_000;
const APPEAL_MIN = 20;
const APPEAL_MAX = 2_000;

/** U37: always enabled; with something missing it says what, above the button, sending nothing. */
export function SubmitClaim({ claim, isFilesBusy, onActed, onReload }: SendingProps) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const action = useClaimAction(onActed);
  const id = useId();
  const key = useAttemptKey(claim.evidence.map((item) => item.id).join(","));
  const [isMissingShown, setIsMissingShown] = useState(false);
  const summary = useRef<HTMLDivElement>(null);
  const missing = missingEvidence(claim);
  useEffect(() => {
    if (isMissingShown) summary.current?.focus();
  }, [isMissingShown]);
  const submit = () => {
    if (missing.length > 0) {
      setIsMissingShown(true);
      return;
    }
    void action.run((guard) => submitClaim(claim.id, key, guard));
  };
  return (
    <section aria-labelledby="claim-submit">
      <h2 id="claim-submit">{tp(locale, "wp.claim.submit")}</h2>
      {isMissingShown && missing.length > 0 && (
        <div
          ref={summary}
          tabIndex={-1}
          role="group"
          className="error-summary"
          aria-labelledby={`${id}-missing`}
        >
          <p id={`${id}-missing`}>
            {tp(locale, "wp.claim.notSubmitted", { count: missing.length })}
          </p>
          <ul>
            {missing.map((item) => (
              <li key={item}>{tp(locale, item)}</li>
            ))}
          </ul>
        </div>
      )}
      <ClaimsRefusalLine refusal={action.refusal} onReload={onReload} />
      <FilesBusyLine id={`${id}-busy`} isShown={isFilesBusy} />
      <button
        type="button"
        disabled={action.isSending || isFilesBusy || !isOnline}
        aria-busy={action.isSending}
        aria-describedby={isFilesBusy ? `${id}-busy` : undefined}
        onClick={submit}
      >
        {tp(locale, "wp.claim.submit")}
      </button>
    </section>
  );
}

/** INFO_REQUESTED: a reply of 1–1000 characters, naming the files added since the request. */
export function ReplyForm({ claim, isFilesBusy, onActed, onReload }: SendingProps) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const action = useClaimAction(onActed);
  const [note, setNote] = useState("");
  const [isEmptyShown, setIsEmptyShown] = useState(false);
  const id = useId();
  const replyFocus = useFocusOnRefusal();
  const { title, reload } = useFormReload(action.clear, onReload);
  const send = () => {
    const trimmed = note.trim();
    if (trimmed === "") {
      setIsEmptyShown(true);
      replyFocus.refused();
      return;
    }
    const added = roundFiles(claim).map((item) => item.id);
    void action.run(async (guard) =>
      withFilesGone(await respondToClaim(claim.id, trimmed, added, guard), added.length),
    );
  };
  return (
    <section aria-labelledby={`${id}-title`}>
      <h2 id={`${id}-title`} ref={title} tabIndex={-1}>
        {tp(locale, "wp.claim.reply")}
      </h2>
      <form
        ref={replyFocus.form}
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          send();
        }}
      >
        <LimitedText
          id={id}
          label={tp(locale, "wp.claim.reply")}
          hint={tp(locale, "wp.claim.replyHint")}
          value={note}
          max={REPLY_MAX}
          error={isEmptyShown && note.trim() === "" ? tp(locale, "wp.claim.replyRequired") : null}
          onChange={setNote}
        />
        <ClaimsRefusalLine refusal={action.refusal} onReload={reload} />
        <FilesBusyLine id={`${id}-busy`} isShown={isFilesBusy} />
        <button
          type="submit"
          disabled={action.isSending || isFilesBusy || !isOnline}
          aria-busy={action.isSending}
          aria-describedby={isFilesBusy ? `${id}-busy` : undefined}
        >
          {tp(locale, "wp.claim.send")}
        </button>
      </form>
    </section>
  );
}

/**
 * REJECTED and appealable: a reason of 20–2000 characters (PROV-03.2) and the files added since
 * the rejection (ST-093, DEC-066), sent once per attempt. The ids go sorted and the attempt is
 * keyed on the reason and the ids, so a retry is the same body and a changed file list is a new
 * attempt (design §4.7).
 */
export function AppealForm({ claim, isFilesBusy, onActed, onReload }: SendingProps) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const action = useClaimAction(onActed);
  const [reason, setReason] = useState("");
  const [isShortShown, setIsShortShown] = useState(false);
  const files = appealFileIds(claim);
  const key = useAttemptKey(JSON.stringify([reason.trim(), files]));
  const id = useId();
  const isShort = reason.trim().length < APPEAL_MIN;
  const appealFocus = useFocusOnRefusal();
  const { title, reload } = useFormReload(action.clear, onReload);
  const send = () => {
    if (isShort) {
      setIsShortShown(true);
      appealFocus.refused();
      return;
    }
    const appeal = { reason: reason.trim(), evidenceIds: files };
    void action.run(async (guard) =>
      withFilesGone(await appealClaim(claim.id, appeal, key, guard), files.length),
    );
  };
  return (
    <section aria-labelledby={`${id}-title`}>
      <h2 id={`${id}-title`} ref={title} tabIndex={-1}>
        {tp(locale, "wp.claim.appeal")}
      </h2>
      <form
        ref={appealFocus.form}
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          send();
        }}
      >
        <LimitedText
          id={id}
          label={tp(locale, "wp.claim.appealReason")}
          hint={tp(locale, "wp.claim.appealHint")}
          value={reason}
          max={APPEAL_MAX}
          error={isShortShown && isShort ? tp(locale, "wp.claim.appealTooShort") : null}
          onChange={setReason}
        />
        {/* W-UX1: what goes is read with the button that sends it; not live, as each upload and
            removal says its own result. */}
        <p id={`${id}-files`}>
          {files.length === 0
            ? tp(locale, "wp.claim.appealNoFiles")
            : tp(locale, "wp.claim.appealFiles", { count: files.length })}
        </p>
        <ClaimsRefusalLine
          refusal={action.refusal}
          codes={{ appeal_not_allowed: { key: "wp.claim.changed" } }}
          onReload={reload}
        />
        <FilesBusyLine id={`${id}-busy`} isShown={isFilesBusy} />
        <button
          type="submit"
          disabled={action.isSending || isFilesBusy || !isOnline}
          aria-busy={action.isSending}
          aria-describedby={describedBy(`${id}-files`, `${id}-busy`, isFilesBusy)}
        >
          {tp(locale, "wp.claim.appeal")}
        </button>
      </form>
    </section>
  );
}

/**
 * A reply or an appeal the API can't take as sent, with files in it: the text was checked here, so
 * one of the files is gone (removed in another tab or on the phone). It reads as a claim that
 * changed, with its reload, which keeps what was typed. Decided from what was sent, as the reload
 * changes the files shown (A-UX4).
 */
function withFilesGone(outcome: ClaimsOutcome<Claim>, sentCount: number): ClaimsOutcome<Claim> {
  return outcome.status === "invalid" && sentCount > 0
    ? { status: "refused", code: "files_gone" }
    : outcome;
}

/**
 * A form's reload: its refusal goes with the button that was pressed, so focus moves to the form's
 * title (A-UX4).
 */
function useFormReload(clearRefusal: () => void, onReload: () => void) {
  const title = useRef<HTMLHeadingElement>(null);
  const reload = () => {
    title.current?.focus();
    clearRefusal();
    onReload();
  };
  return { title, reload };
}

/** Why the button below is off. Not live: the upload and the removal say their own progress. */
function FilesBusyLine({ id, isShown }: { id: string; isShown: boolean }) {
  const { locale } = useProviderLocale();
  return isShown ? <p id={id}>{tp(locale, "wp.claim.filesBusy")}</p> : null;
}

/** U39: the sheet says what happens; Withdraw goes once per attempt. */
export function WithdrawClaim({ claim, onActed, onReload }: Props) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const action = useClaimAction(onActed);
  const key = useAttemptKey(`${claim.id}:${claim.status}`);
  const [isOpen, setIsOpen] = useState(false);
  return (
    <section aria-label={tp(locale, "wp.claim.withdraw")}>
      {/* While the sheet is open its refusal is said inside it: the page behind is inert. */}
      {!isOpen && <ClaimsRefusalLine refusal={action.refusal} onReload={onReload} />}
      <button type="button" disabled={!isOnline} onClick={() => setIsOpen(true)}>
        {tp(locale, "wp.claim.withdraw")}
      </button>
      <ConfirmSheet
        isOpen={isOpen}
        title={namedLine(locale, "wp.claim.withdrawSheet.title", claim.target.name)}
        // DEC-100: one never submitted loses its files and note, which can't be undone.
        description={tp(
          locale,
          claim.status === "DRAFT"
            ? "wp.claim.withdrawSheet.draftBody"
            : "wp.claim.withdrawSheet.body",
        )}
        keepLabel={tp(locale, "wp.claim.withdrawSheet.keep")}
        confirmLabel={tp(locale, "wp.claim.withdrawSheet.confirm")}
        canConfirm={isOnline}
        isSending={action.isSending}
        onKeep={() => setIsOpen(false)}
        onConfirm={() => {
          void action
            .run((guard) => withdrawClaim(claim.id, key, guard))
            .then((isDone) => {
              if (isDone) setIsOpen(false);
            });
        }}
      >
        <ClaimsRefusalLine refusal={action.refusal} onReload={onReload} />
      </ConfirmSheet>
    </section>
  );
}

type TextProps = {
  id: string;
  label: string;
  hint: string;
  value: string;
  max: number;
  error: string | null;
  onChange: (next: string) => void;
};

/** A text area with its hint, its counter (U41) and its error, all read with it. */
function LimitedText({ id, label, hint, value, max, error, onChange }: TextProps) {
  const { locale } = useProviderLocale();
  const described = [`${id}-hint`, `${id}-count`, error === null ? null : `${id}-error`]
    .filter((part) => part !== null)
    .join(" ");
  return (
    <p>
      <label htmlFor={`${id}-text`}>{label}</label>
      <span id={`${id}-hint`}>{hint}</span>
      <textarea
        id={`${id}-text`}
        dir="auto"
        value={value}
        maxLength={max}
        aria-invalid={error !== null}
        aria-describedby={described}
        onChange={(event) => onChange(event.target.value)}
      />
      <span id={`${id}-count`}>
        {tp(locale, "wp.claim.characters", { count: value.length, max })}
      </span>
      <FieldError id={`${id}-error`}>{error}</FieldError>
    </p>
  );
}
