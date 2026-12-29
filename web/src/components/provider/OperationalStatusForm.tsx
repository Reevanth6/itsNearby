"use client";

import { useEffect, useRef, useState } from "react";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { FieldProblems } from "@/lib/field-problems";
import { t, type Locale } from "@/lib/i18n";
import {
  setOperationalStatus,
  type OperationalChange,
  type ProviderBusiness,
  type ProviderRefusal,
} from "@/lib/provider-api";
import { ConfirmSheet } from "./ConfirmSheet";
import { useProviderLocale } from "./ProviderLocale";
import { SupportLink } from "./ProviderParts";
import { businessName } from "./ProviderShell";
import { SaveRefusal } from "./SaveRefusal";
import { useIsOnline } from "./useIsOnline";
import { useBusiness } from "./useProviderBusiness";

// SCR-WP-04's "Is your business open?" (ST-053 slice b; design §12, §17.3, §20 U5; API-40.15;
// AC-b8, AC-b9): a radio group; a temporary closure takes a reason and an optional reopening date;
// a permanent one goes through the ConfirmSheet, which needs a reason (D036). Only the owner sees
// it; a permanently closed business is read-only ("Contact support to reopen").

type Choice = "ACTIVE" | "TEMPORARILY_CLOSED" | "PERMANENTLY_CLOSED";

/** API-40.15's reason codes for each choice (`OperationalStatusRules`); the API checks again. */
const REASONS: Readonly<Record<Choice, readonly string[]>> = {
  ACTIVE: ["REOPENED"],
  TEMPORARILY_CLOSED: ["RENOVATION", "HOLIDAY", "SEASONAL", "PERSONAL", "OTHER"],
  PERMANENTLY_CLOSED: ["CLOSED_BY_OWNER", "MOVED", "OTHER"],
};

const NO_FIELDS: ProviderRefusal = { status: "invalid", fields: [] };

/** What customers will see, counted over the branches they can see (U13). */
function closeSheetBody(publishedBranchCount: number, locale: Locale): string {
  return publishedBranchCount === 0
    ? tp(locale, "wp.profile.closeSheet.bodyNoBranches")
    : tp(locale, "wp.profile.closeSheet.body", { count: publishedBranchCount });
}

/** API-40.15 takes a reopening date from today in IST (`OperationalStatusRules`). */
function todayInIndia(): string {
  return new Date().toLocaleDateString("en-CA", { timeZone: "Asia/Kolkata" });
}

const CHOICES: readonly Choice[] = ["ACTIVE", "TEMPORARILY_CLOSED", "PERMANENTLY_CLOSED"];

function choiceLabel(choice: Choice, locale: Locale): string {
  if (choice === "ACTIVE") return tp(locale, "wp.profile.state.ACTIVE");
  return t(
    locale,
    choice === "TEMPORARILY_CLOSED" ? "profile.temporarilyClosed" : "profile.permanentlyClosed",
  );
}

const isChoice = (status: string): status is Choice =>
  (CHOICES as readonly string[]).includes(status);

export function OperationalStatusForm() {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const heading = useRef<HTMLHeadingElement>(null);
  // How many saves succeeded; each moves focus to the heading (U10), even when the form it came
  // from has gone (a permanent closure leaves only the read-only line).
  const [savedCount, setSavedCount] = useState(0);
  const [isSaved, setIsSaved] = useState(false);
  useEffect(() => {
    if (savedCount > 0) heading.current?.focus();
  }, [savedCount]);
  if (!business.permissions.includes("business.profile.edit")) return null;
  const status = business.operationalStatus;
  return (
    <section aria-labelledby="operational-status">
      <h2 id="operational-status" ref={heading} tabIndex={-1}>
        {tp(locale, "wp.profile.state.title")}
      </h2>
      {status === "PERMANENTLY_CLOSED" && (
        <>
          <p>{tp(locale, "wp.profile.state.permanentReadOnly")}</p>
          <SupportLink />
        </>
      )}
      {/* The shell says why, and whom to ask (ST-081). */}
      {status === "SUSPENDED" && <p>{tp(locale, "wp.suspended.readOnly")}</p>}
      {isChoice(status) && status !== "PERMANENTLY_CLOSED" && (
        <StatusChoice
          business={business}
          current={status}
          onSaving={() => setIsSaved(false)}
          onSaved={() => {
            setIsSaved(true);
            setSavedCount((count) => count + 1);
          }}
        />
      )}
      {/* At the section, so it outlives a form a permanent closure removes (U10, U16). */}
      <p role="status">{isSaved ? tp(locale, "wp.common.saved") : ""}</p>
    </section>
  );
}

type Typed = { status: Choice; reopensOn: string };

const DATE_PROBLEM: FieldProblems<ProviderCopyKey> = { reopensOn: "wp.error.reopensOnPast" };

const problemsOf = ({ status, reopensOn }: Typed): FieldProblems<ProviderCopyKey> =>
  status === "TEMPORARILY_CLOSED" && reopensOn !== "" && reopensOn < todayInIndia()
    ? DATE_PROBLEM
    : {};

type ChoiceProps = {
  business: ProviderBusiness;
  current: Choice;
  onSaving: () => void;
  onSaved: () => void;
};

function StatusChoice({ business, current, onSaving, onSaved }: ChoiceProps) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const [choice, setChoice] = useState<Choice>(current);
  const [reason, setReason] = useState<string | null>(
    current === "ACTIVE" ? null : business.operationalReasonCode,
  );
  const [reopensOn, setReopensOn] = useState(business.reopensOn ?? "");
  const dateInput = useRef<HTMLInputElement>(null);
  const fields = useFieldProblems({ status: choice, reopensOn }, problemsOf);
  const refuseDate = () => fields.refuseUnseen(DATE_PROBLEM);
  const state = useStatusSave(business, { onSaving, onSaved, onDateRefused: refuseDate });
  const [isConfirming, setIsConfirming] = useState(false);
  const pick = (next: Choice) => {
    setChoice(next);
    setReason(next === current ? business.operationalReasonCode : null);
  };
  const change: OperationalChange = {
    status: choice,
    reasonCode: choice === "ACTIVE" ? "REOPENED" : (reason ?? ""),
    reopensOn: choice === "TEMPORARILY_CLOSED" && reopensOn !== "" ? reopensOn : null,
  };
  const submit = () => {
    if (choice === "PERMANENTLY_CLOSED") return setIsConfirming(true);
    // A half-typed date reads as none, and would be left out without a word.
    if (dateInput.current?.validity.badInput) return refuseDate();
    if (fields.check()) state.save(change);
  };
  const isUnchanged =
    choice === current &&
    (choice === "ACTIVE" ||
      (reason === business.operationalReasonCode && change.reopensOn === business.reopensOn));
  const canSave =
    isOnline &&
    !state.isSending &&
    !isUnchanged &&
    (choice !== "TEMPORARILY_CLOSED" || reason !== null);
  return (
    <form
      ref={fields.form}
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        submit();
      }}
    >
      <fieldset>
        <legend>{tp(locale, "wp.profile.state.title")}</legend>
        {CHOICES.map((option) => (
          <label key={option}>
            <input
              type="radio"
              name="operational-status"
              value={option}
              checked={choice === option}
              onChange={() => pick(option)}
            />
            {choiceLabel(option, locale)}
          </label>
        ))}
      </fieldset>
      <p>{tp(locale, "wp.profile.state.notAccount")}</p>
      {choice === "TEMPORARILY_CLOSED" && (
        <>
          <ReasonGroup
            choice={choice}
            reason={reason}
            onChange={setReason}
            legendKey="wp.profile.state.reasonLegend"
          />
          <FormField
            id="reopens-on"
            label={tp(locale, "wp.profile.state.reopensOn")}
            problem={fields.problems.reopensOn && tp(locale, fields.problems.reopensOn)}
          >
            {(control) => (
              <input
                {...control}
                ref={dateInput}
                type="date"
                min={todayInIndia()}
                value={reopensOn}
                onChange={(event) => setReopensOn(event.target.value)}
              />
            )}
          </FormField>
        </>
      )}
      <p role="status">{isOnline ? "" : tp(locale, "wp.common.offline")}</p>
      {/* A refused date is said under the date (U20); a 400 about anything else this form can't
          point at reads as the general line, never as nothing (security review of slice b). */}
      <SaveRefusal
        refusal={state.refusal?.status === "invalid" ? NO_FIELDS : state.refusal}
        onReload={state.reloadLatest}
      />
      <button type="submit" disabled={!canSave} aria-busy={state.isSending}>
        {tp(locale, "wp.profile.state.save")}
      </button>
      <ConfirmSheet
        isOpen={isConfirming}
        title={tp(locale, "wp.profile.closeSheet.title", {
          business: businessName(business, locale),
        })}
        description={closeSheetBody(business.publishedBranchCount, locale)}
        keepLabel={tp(locale, "wp.profile.closeSheet.keep")}
        confirmLabel={tp(locale, "wp.profile.closeSheet.confirm")}
        canConfirm={reason !== null && isOnline}
        isSending={state.isSending}
        onKeep={() => setIsConfirming(false)}
        onConfirm={() => state.save(change, () => setIsConfirming(false))}
      >
        <SupportLink />
        <p>{tp(locale, "wp.profile.closeSheet.account")}</p>
        <ReasonGroup
          choice="PERMANENTLY_CLOSED"
          reason={reason}
          onChange={setReason}
          legendKey="wp.profile.closeSheet.reason"
        />
      </ConfirmSheet>
    </form>
  );
}

type ReasonProps = {
  choice: Choice;
  reason: string | null;
  onChange: (reason: string) => void;
  legendKey: ProviderCopyKey;
};

/** §20 U5: a radio group with a visible legend, never a select. */
function ReasonGroup({ choice, reason, onChange, legendKey }: ReasonProps) {
  const { locale } = useProviderLocale();
  return (
    <fieldset>
      <legend>{tp(locale, legendKey)}</legend>
      {REASONS[choice].map((code) => (
        <label key={code}>
          <input
            type="radio"
            name={`reason-${choice}`}
            value={code}
            checked={reason === code}
            onChange={() => onChange(code)}
          />
          {tp(locale, `wp.profile.reason.${code}` as ProviderCopyKey)}
        </label>
      ))}
    </fieldset>
  );
}

const isAboutDate = (refusal: ProviderRefusal): boolean =>
  refusal.status === "invalid" && refusal.fields.some(({ field }) => field === "reopensOn");

/** One API-40.15 save at a time; an answer for a page that has gone is dropped (§18 F7). */
function useStatusSave(
  business: ProviderBusiness,
  events: { onSaving: () => void; onSaved: () => void; onDateRefused: () => void },
) {
  const { replace, reload } = useBusiness();
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<ProviderRefusal | null>(null);
  const isMounted = useRef(true);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);
  const save = (change: OperationalChange, onDone?: () => void) => {
    setIsSending(true);
    setRefusal(null);
    events.onSaving();
    void setOperationalStatus(business, change).then((outcome) => {
      if (!isMounted.current) return;
      setIsSending(false);
      onDone?.();
      if (outcome.status !== "found") {
        if (isAboutDate(outcome)) events.onDateRefused();
        else setRefusal(outcome);
        return;
      }
      const saved = outcome.value;
      replace({
        ...business,
        operationalStatus: saved.operationalStatus,
        operationalReasonCode: saved.reasonCode,
        reopensOn: saved.reopensOn,
        version: saved.version,
      });
      events.onSaved();
    });
  };
  return { isSending, refusal, save, reloadLatest: reload };
}
