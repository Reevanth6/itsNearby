"use client";

import Link from "next/link";
import { useEffect, useRef } from "react";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { CreateState } from "./useCreateOffer";
import type { Special } from "./useOfferEditor";
import { SignInLink } from "../../ProviderRefusalNotice";
import { waitText } from "../../wait-text";

// The editor's buttons and the states of a save (ST-053 slice e2; design §41.10 "Saving", D-E2-5,
// E2-UX3, E2-UX13, S-94): "Save as draft", and "Save and publish" for those who may publish; a
// draft's creator is told drafts are published after verification. With no answer the form stays
// held, and the notice, focused, says Try again won't make a second copy.

type Props = {
  locale: Locale;
  canPublish: boolean;
  sending: CreateState;
  special: Special;
  listPath: string;
  returnTo: string;
  onSave: (isPublish: boolean) => void;
  onCancel: () => void;
  onTryAgain: () => void;
  onDiscard: () => void;
};

export function SavePanel(props: Props) {
  const { locale, sending } = props;
  const isLocked = sending.isSending || sending.held !== null;
  return (
    <>
      {sending.held !== null && <NoAnswer {...props} waitSeconds={sending.held.waitSeconds} />}
      {props.special === "landed" && (
        <div role="alert" className="offer-landed">
          <p>{tp(locale, "wp.offer.unknown.landed")}</p>
          <Link href={props.listPath}>{tp(locale, "wp.offer.unknown.toList")}</Link>
        </div>
      )}
      {props.special === "signed-out" && <SignInLink returnTo={props.returnTo} />}
      {/* B8: there before the save starts, so "Saving…" is announced. */}
      <p role="status" className="visually-hidden">
        {sending.isSending ? tp(locale, "wp.offer.saving") : ""}
      </p>
      <p className="offer-actions">
        {props.canPublish && (
          <>
            <SaveButton isLocked={isLocked} isPrimary onClick={() => props.onSave(true)}>
              {tp(locale, "wp.offer.saveAndPublish")}
            </SaveButton>{" "}
          </>
        )}
        <SaveButton
          isLocked={isLocked}
          isPrimary={!props.canPublish}
          onClick={() => props.onSave(false)}
        >
          {tp(locale, "wp.offer.save")}
        </SaveButton>{" "}
        <button type="button" disabled={isLocked} onClick={props.onCancel}>
          {tp(locale, "wp.offer.cancel")}
        </button>
      </p>
      <p className="offer-hint">
        {tp(locale, "wp.offer.save.draftHint")}
        {!props.canPublish && <> {tp(locale, "wp.catalog.publishAfterVerification")}</>}
      </p>
    </>
  );
}

/** B8: `aria-disabled`, not `disabled`, so the button pressed keeps focus while it saves. */
export function SaveButton(props: {
  isLocked: boolean;
  onClick: () => void;
  children: string;
  /** e3a: "Saving confirms only what you changed" (E3-UX3 e). */
  describedBy?: string;
  /** The page's one amber button (UX-DS-01). */
  isPrimary?: boolean;
}) {
  return (
    <button
      type="button"
      className={props.isPrimary === true ? "primary" : undefined}
      aria-disabled={props.isLocked}
      aria-describedby={props.describedBy}
      onClick={() => {
        if (!props.isLocked) props.onClick();
      }}
    >
      {props.children}
    </button>
  );
}

function NoAnswer(props: Props & { waitSeconds: number | null }) {
  const { locale, sending } = props;
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    // S-94: while the form is held, focus is on what says why.
    box.current?.focus();
  }, []);
  return (
    <div ref={box} tabIndex={-1} role="alert" className="offer-unknown">
      <h2>{tp(locale, "wp.offer.unknown.title")}</h2>
      <p>{tp(locale, "wp.offer.unknown.body")}</p>
      {props.waitSeconds !== null && (
        <p>{tp(locale, "wp.common.tryAgainIn", { time: waitText(props.waitSeconds, locale) })}</p>
      )}
      <button
        type="button"
        disabled={sending.isSending || props.waitSeconds !== null}
        onClick={props.onTryAgain}
      >
        {tp(locale, "wp.common.retry")}
      </button>{" "}
      <button type="button" disabled={sending.isSending} onClick={props.onDiscard}>
        {tp(locale, "wp.offer.unknown.discard")}
      </button>
    </div>
  );
}
