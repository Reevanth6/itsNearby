"use client";

import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import { FORM_COPY, RETRY_LABELS } from "@/components/admin/enforcement/labels";
import {
  ReasonFields,
  whyProblems,
  type StaffWhy,
} from "@/components/admin/enforcement/ReasonFields";
import { useKeptChange } from "@/components/admin/enforcement/useKeptChange";
import { useOpener } from "@/components/admin/enforcement/useOpener";
import { StaffRefusalNotice } from "@/components/admin/StaffRefusalNotice";
import { useFieldProblems } from "@/components/use-field-problems";
import type { BranchRefusal } from "@/lib/branch-review-api";
import { stopShowingWebsite } from "@/lib/business-website-api";
import { randomId } from "@/lib/random-id";
import { WEBSITE_CARD_COPY, WEBSITE_COPY } from "./labels";

// Taking an approved website away from customers (ST-121 design §5; DEC-107 item 5). It is done as
// a suspension is, but without an authenticator code: the shop stays, and the owner can ask again.

type Props = {
  businessId: string;
  /** The link this page read: the API refuses when customers get another one by now. */
  website: string;
  returnTo: string;
  onDone: (line: string) => void;
  onReload: () => void;
};

export function StopShowing(props: Props) {
  const { isOpen, opener, open, close, cancel } = useOpener();
  if (!isOpen) {
    return (
      <button ref={opener} type="button" className="enforcement-open" onClick={open}>
        {WEBSITE_CARD_COPY.stop}
      </button>
    );
  }
  return (
    <StopForm
      {...props}
      onCancel={(isUnknown) => {
        cancel();
        // The link may be gone: the page is read again rather than left as it was.
        if (isUnknown) props.onReload();
      }}
      onDone={(line) => {
        // Gone before the page is read again, so nothing can be sent twice.
        close();
        props.onDone(line);
      }}
    />
  );
}

type Sent = { why: StaffWhy; idempotencyKey: string };

const REASONS = Object.entries(WEBSITE_COPY.reasons.REJECT);

function StopForm(props: Props & { onCancel: (isUnknown: boolean) => void }) {
  const { businessId, website, returnTo, onDone, onReload, onCancel } = props;
  const ids = useId();
  const [why, setWhy] = useState<StaffWhy>({ reasonCode: "", note: "" });
  const { isSending, refusal, isRetry, send, clearRefusal } = useKeptChange<Sent, BranchRefusal>(
    (sent) => stopShowingWebsite(businessId, { website, ...sent.why }, sent.idempotencyKey),
    () => onDone(WEBSITE_CARD_COPY.done),
  );
  const { form, problems, check } = useFieldProblems(why, whyProblems);
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), []);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (isSending || !check()) return;
    void send(async () => ({ status: "done", value: { why, idempotencyKey: randomId() } }));
  }

  const texts = WEBSITE_CARD_COPY.refusals;
  return (
    <section className="enforcement-form" aria-labelledby={`${ids}-heading`}>
      <h3 id={`${ids}-heading`} ref={heading} tabIndex={-1}>
        {WEBSITE_CARD_COPY.heading}
      </h3>
      <p>{WEBSITE_CARD_COPY.consequence}</p>
      <form ref={form} onSubmit={submit} noValidate>
        <ReasonFields
          ids={ids}
          why={why}
          reasons={REASONS}
          problems={problems}
          isLocked={isSending || isRetry}
          onChange={(next) => {
            setWhy(next);
            clearRefusal();
          }}
        />
        {refusal !== null && (
          <StaffRefusalNotice
            refusal={refusal}
            returnTo={returnTo}
            texts={isRetry ? { ...texts, unavailable: FORM_COPY.lost } : texts}
            // "Try again" is the form's own button, which sends the same change again.
            retryLabels={WEBSITE_CARD_COPY.retryLabels}
            onRetry={() => {
              clearRefusal();
              onReload();
            }}
          />
        )}
        {/* Not `disabled`: that would drop the keyboard while it sends (WCAG 2.4.3). */}
        <button type="submit" aria-disabled={isSending}>
          {isSending
            ? FORM_COPY.saving
            : isRetry
              ? RETRY_LABELS.unavailable
              : WEBSITE_CARD_COPY.stop}
        </button>{" "}
        <button type="button" disabled={isSending} onClick={() => onCancel(isRetry)}>
          {FORM_COPY.cancel}
        </button>
      </form>
    </section>
  );
}
