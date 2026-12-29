"use client";

import { useEffect, useId, useRef, useState } from "react";
import { FieldError } from "@/components/FieldError";
import { useFieldProblems } from "@/components/use-field-problems";
import { checkDuplicates, type ClaimsOutcome, type DuplicateCandidate } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import type { FieldProblems } from "@/lib/field-problems";
import { ClaimsRefusalLine } from "../claim/ClaimsRefusalLine";
import { describedBy } from "../described-by";
import { useProviderLocale } from "../ProviderLocale";
import { useCallGuard } from "../use-call-guard";
import { useIsOnline } from "../useIsOnline";
import { Candidates, TooManySearches } from "./Candidates";
import type { ChosenBusiness } from "./Onboarding";

// Step 1, "Find your business" (ST-053 slice f; design §27.2, §28.3 U31, U32; API-40.2; AC-f1):
// a name and an optional phone, checked only from the Search button. The answer is said in a
// status region that takes focus: the candidates, or that there were none (never a silent jump).

export type FindForm = { name: string; phone: string };

const NAME_MIN = 2;
const NAME_MAX = 120;

/** API-40.2's phone (`IndianPhone`): 10 digits, after an optional +91, 91 or 0. */
export function nationalPhone(text: string): string | null {
  const digits = text.replace(/[\s()-]/g, "").replace(/^(\+91|91(?=\d{10}$)|0(?=\d{10}$))/, "");
  return /^[1-9]\d{9}$/.test(digits) ? digits : null;
}

/** What is wrong with the name and the phone, as codes the page says in words. */
function problemsOf(form: FindForm): FieldProblems<"short" | "long" | "invalid"> {
  const { length } = form.name.trim();
  return {
    ...(length < NAME_MIN && { name: "short" }),
    ...(length > NAME_MAX && { name: "long" }),
    ...(form.phone.trim() !== "" && nationalPhone(form.phone) === null && { phone: "invalid" }),
  };
}

type Props = {
  form: FindForm;
  onChange: (next: FindForm) => void;
  onClaim: (business: ChosenBusiness) => void;
  /** Whether the person saw candidates and chose "None of these" (API-40.3's acknowledgement). */
  onCreate: (acknowledged: boolean) => void;
};

export function FindStep({ form, onChange, onClaim, onCreate }: Props) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const id = useId();
  const [isSending, setIsSending] = useState(false);
  const [answer, setAnswer] = useState<ClaimsOutcome<DuplicateCandidate[]> | null>(null);
  const result = useRef<HTMLDivElement>(null);
  const isMounted = useRef(true);
  // A ref, not `isSending`: two sends before the next render must still see the first (lessons).
  const isRunning = useRef(false);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);
  useEffect(() => {
    if (answer?.status === "found") result.current?.focus();
  }, [answer]);

  const fields = useFieldProblems(form, problemsOf);
  const isNameWrong = fields.problems.name !== undefined;
  const isPhoneWrong = fields.problems.phone !== undefined;
  const guard = useCallGuard();
  const search = async () => {
    if (!fields.check() || isRunning.current) return;
    isRunning.current = true;
    setIsSending(true);
    setAnswer(null);
    const phone = form.phone.trim() === "" ? null : nationalPhone(form.phone);
    const outcome = await checkDuplicates(form.name.trim(), phone, guard());
    isRunning.current = false;
    if (!isMounted.current) return;
    setIsSending(false);
    setAnswer(outcome);
  };

  return (
    <form
      ref={fields.form}
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        void search();
      }}
    >
      <p>
        <label htmlFor={`${id}-name`}>{tp(locale, "wp.onb.find.name")}</label>
        <span id={`${id}-name-hint`}>{tp(locale, "wp.onb.find.nameHint")}</span>
        <input
          id={`${id}-name`}
          value={form.name}
          maxLength={NAME_MAX}
          dir="auto"
          autoComplete="organization"
          aria-invalid={isNameWrong}
          aria-describedby={describedBy(`${id}-name-hint`, `${id}-name-error`, isNameWrong)}
          onChange={(event) => onChange({ ...form, name: event.target.value })}
        />
        {isNameWrong && (
          <FieldError id={`${id}-name-error`}>
            {fields.problems.name === "short"
              ? tp(locale, "wp.error.tooShort", { min: NAME_MIN })
              : tp(locale, "wp.error.tooLong", { max: NAME_MAX })}
          </FieldError>
        )}
      </p>
      <p>
        <label htmlFor={`${id}-phone`}>{tp(locale, "wp.onb.find.phone")}</label>
        <span id={`${id}-phone-hint`}>{tp(locale, "wp.onb.find.phoneHint")}</span>
        <input
          id={`${id}-phone`}
          type="tel"
          inputMode="tel"
          autoComplete="off"
          value={form.phone}
          aria-invalid={isPhoneWrong}
          aria-describedby={describedBy(`${id}-phone-hint`, `${id}-phone-error`, isPhoneWrong)}
          onChange={(event) => onChange({ ...form, phone: event.target.value })}
        />
        {isPhoneWrong && (
          <FieldError id={`${id}-phone-error`}>{tp(locale, "wp.onb.find.phoneInvalid")}</FieldError>
        )}
      </p>
      {!isOnline && <p>{tp(locale, "wp.common.offline")}</p>}
      <button type="submit" disabled={isSending || !isOnline} aria-busy={isSending}>
        {tp(locale, "wp.onb.find.search")}
      </button>
      <div ref={result} tabIndex={-1} role="status">
        {answer?.status === "found" &&
          (answer.value.length === 0 ? (
            <>
              <p>{tp(locale, "wp.onb.find.none")}</p>
              <button type="button" onClick={() => onCreate(false)}>
                {tp(locale, "wp.onb.find.addNew")}
              </button>
            </>
          ) : (
            <Candidates
              heading={tp(locale, "wp.onb.find.results")}
              candidates={answer.value}
              onClaim={onClaim}
              onNone={() => onCreate(true)}
            />
          ))}
      </div>
      {answer !== null && answer.status !== "found" && <SearchRefusal answer={answer} />}
    </form>
  );
}

/** U32: a 429 says "Too many searches" with the wait; other refusals as every step says them. */
function SearchRefusal({
  answer,
}: {
  answer: Exclude<ClaimsOutcome<unknown>, { status: "found" }>;
}) {
  const { locale } = useProviderLocale();
  if (answer.status !== "rate-limited") {
    return <ClaimsRefusalLine refusal={answer} />;
  }
  return <TooManySearches retryAfterSeconds={answer.retryAfterSeconds} locale={locale} />;
}
