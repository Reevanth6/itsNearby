"use client";

import { useEffect, useId, useRef, useState } from "react";
import { checkDuplicates, type ClaimsOutcome, type DuplicateCandidate } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import { ClaimsRefusalLine } from "../claim/ClaimsRefusalLine";
import { describedBy } from "../described-by";
import { useProviderLocale } from "../ProviderLocale";
import { useCallGuard } from "../use-call-guard";
import { useFocusOnRefusal } from "../use-focus-on-refusal";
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
  const [isChecked, setIsChecked] = useState(false);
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

  const name = form.name.trim();
  const nameProblem = name.length < NAME_MIN ? "short" : name.length > NAME_MAX ? "long" : null;
  const phone = form.phone.trim() === "" ? null : nationalPhone(form.phone);
  const isPhoneWrong = form.phone.trim() !== "" && phone === null;

  const focus = useFocusOnRefusal();
  const guard = useCallGuard();
  const search = async () => {
    setIsChecked(true);
    if (nameProblem !== null || isPhoneWrong) {
      focus.refused();
      return;
    }
    if (isRunning.current) return;
    isRunning.current = true;
    setIsSending(true);
    setAnswer(null);
    const outcome = await checkDuplicates(name, phone, guard());
    isRunning.current = false;
    if (!isMounted.current) return;
    setIsSending(false);
    setAnswer(outcome);
  };

  return (
    <form
      ref={focus.form}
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
          aria-invalid={isChecked && nameProblem !== null}
          aria-describedby={describedBy(
            `${id}-name-hint`,
            `${id}-name-error`,
            isChecked && nameProblem !== null,
          )}
          onChange={(event) => onChange({ ...form, name: event.target.value })}
        />
        {isChecked && nameProblem !== null && (
          <span id={`${id}-name-error`}>
            {nameProblem === "short"
              ? tp(locale, "wp.error.tooShort", { min: NAME_MIN })
              : tp(locale, "wp.error.tooLong", { max: NAME_MAX })}
          </span>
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
          aria-invalid={isChecked && isPhoneWrong}
          aria-describedby={describedBy(
            `${id}-phone-hint`,
            `${id}-phone-error`,
            isChecked && isPhoneWrong,
          )}
          onChange={(event) => onChange({ ...form, phone: event.target.value })}
        />
        {isChecked && isPhoneWrong && (
          <span id={`${id}-phone-error`}>{tp(locale, "wp.onb.find.phoneInvalid")}</span>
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
