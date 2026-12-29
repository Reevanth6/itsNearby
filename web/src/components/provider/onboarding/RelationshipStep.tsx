"use client";

import { useRouter } from "next/navigation";
import { useEffect, useId, useRef, useState } from "react";
import { FieldError } from "@/components/FieldError";
import { useFieldProblems } from "@/components/use-field-problems";
import { createClaim, type Claim, type ClaimsOutcome } from "@/lib/claims-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { FieldProblems } from "@/lib/field-problems";
import { ClaimsRefusalLine, type CodeLine } from "../claim/ClaimsRefusalLine";
import { useAttemptKey } from "../claim/useClaimAction";
import { claimPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { useCallGuard } from "../use-call-guard";
import { useIsOnline } from "../useIsOnline";
import type { ChosenBusiness } from "./Onboarding";

// Step 3, "Your relationship" (ST-053 slice f; design §27.2, §28.3 U34, U44; API-40.18; AC-f1,
// AC-f2): the business by name with "Change", owner or representative, an optional note. The
// claim's create goes once per attempt, and its page comes next.

const RELATIONSHIPS = ["OWNER", "AUTHORIZED_REPRESENTATIVE"] as const;
const NOTE_MAX = 1_000;

/** U44: each refusal of API-40.18 in its own words; a verified business points at support (U31). */
const CLAIM_CODES: Readonly<Record<string, CodeLine>> = {
  claim_already_open: { key: "wp.claim.alreadyOpen", withClaims: true },
  conflict: { key: "wp.claim.tooManyOpen", withClaims: true },
  ownership_transfer_required: { key: "wp.onb.find.notClaimable", withSupport: true },
};

type Props = { business: ChosenBusiness; onChange: () => void };

const problemsOf = (typed: { relationship: string | null }): FieldProblems<ProviderCopyKey> =>
  typed.relationship === null ? { relationship: "wp.onb.rel.required" } : {};

export function RelationshipStep({ business, onChange }: Props) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const router = useRouter();
  const id = useId();
  const [relationship, setRelationship] = useState<string | null>(null);
  const [note, setNote] = useState("");
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<Exclude<ClaimsOutcome<Claim>, { status: "found" }> | null>(
    null,
  );
  const claim = {
    businessId: business.businessId,
    relationship: relationship ?? "",
    note: note.trim() || null,
  };
  const key = useAttemptKey(JSON.stringify(claim));
  const isMounted = useRef(true);
  // A ref, not `isSending`: two sends before the next render must still see the first (lessons).
  const isRunning = useRef(false);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);

  const { form, problems, check } = useFieldProblems({ relationship }, problemsOf);
  const guard = useCallGuard();
  const start = async () => {
    if (!check() || isRunning.current) return;
    isRunning.current = true;
    setIsSending(true);
    setRefusal(null);
    const outcome = await createClaim(claim, key, guard());
    isRunning.current = false;
    if (!isMounted.current) return;
    setIsSending(false);
    if (outcome.status === "found") router.push(claimPath(outcome.value.id));
    else setRefusal(outcome);
  };

  const isMissing = problems.relationship !== undefined;
  const claiming = tp(locale, "wp.onb.rel.claiming", { business: business.name });
  return (
    <form
      ref={form}
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        void start();
      }}
    >
      <p>
        <span dir="auto">{claiming}</span>{" "}
        <button type="button" onClick={onChange}>
          {tp(locale, "wp.onb.rel.change")}
        </button>
      </p>
      <fieldset>
        <legend>{tp(locale, "wp.onb.rel.legend")}</legend>
        {RELATIONSHIPS.map((value) => (
          <label key={value}>
            <input
              type="radio"
              name={`${id}-relationship`}
              value={value}
              checked={relationship === value}
              aria-describedby={isMissing ? `${id}-error` : undefined}
              aria-invalid={isMissing}
              onChange={() => setRelationship(value)}
            />
            {tp(locale, `wp.onb.rel.${value}`)}
          </label>
        ))}
        <FieldError id={`${id}-error`}>
          {problems.relationship && tp(locale, problems.relationship)}
        </FieldError>
      </fieldset>
      <p>
        <label htmlFor={`${id}-note`}>{tp(locale, "wp.onb.rel.note")}</label>
        <textarea
          id={`${id}-note`}
          dir="auto"
          value={note}
          maxLength={NOTE_MAX}
          onChange={(event) => setNote(event.target.value)}
        />
      </p>
      <ClaimsRefusalLine refusal={refusal} codes={CLAIM_CODES} />
      {!isOnline && <p>{tp(locale, "wp.common.offline")}</p>}
      <button type="submit" disabled={isSending || !isOnline} aria-busy={isSending}>
        {tp(locale, "wp.onb.rel.start")}
      </button>
    </form>
  );
}
