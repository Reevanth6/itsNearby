"use client";

import { useEffect, useRef, useState, type FormEvent } from "react";
import {
  ConsentBoxes,
  NO_CONSENTS,
  UnderAgeNotice,
  type Consents,
} from "@/app/[locale]/signin/ConsentBoxes";
import { useFieldProblems } from "@/components/use-field-problems";
import { ApiError } from "@/lib/auth";
import type { FieldProblems } from "@/lib/field-problems";
import { t, type CopyKey, type Locale } from "@/lib/i18n";
import { recordRequiredConsents } from "@/lib/required-consents";

type ConsentStepProps = {
  locale: Locale;
  /** Who is asked: nothing is recorded for anyone else who signs in meanwhile. */
  userId: string;
  onGiven?: () => void;
  /** Goes on without them (LEG-02); without it, a link to the home page. */
  onBrowse?: () => void;
};

const problemsOf = ({ acceptsLegal }: Consents): FieldProblems<CopyKey> =>
  acceptsLegal ? {} : { legal: "signin.consent.legalRequired" };

/**
 * The consents again, for someone who is signed in: the terms changed since they accepted them, or
 * the sign-in ended before they were recorded (BUG-038, ID-02.0, DEC-006). The boxes are step 1's.
 */
export function ConsentStep({ locale, userId, onGiven, onBrowse }: ConsentStepProps) {
  const [consents, setConsents] = useState(NO_CONSENTS);
  const { form, problems, check } = useFieldProblems(consents, problemsOf);
  const [problem, setProblem] = useState<CopyKey | null>(null);
  const [isUnderAgeNoticeShown, setIsUnderAgeNoticeShown] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const sending = useRef<AbortController>(undefined);
  useEffect(() => () => sending.current?.abort(), []);

  async function goOn(event: FormEvent): Promise<void> {
    event.preventDefault();
    setProblem(null);
    setIsUnderAgeNoticeShown(false);
    if (!check()) return;
    if (!consents.isAdult) return setIsUnderAgeNoticeShown(true);
    const { signal } = (sending.current = new AbortController());
    setIsBusy(true);
    try {
      await recordRequiredConsents({ signal, userId });
      if (!signal.aborted) onGiven?.();
    } catch (error) {
      const isUnreached = error instanceof ApiError && error.code === "network";
      setProblem(isUnreached ? "err.NETWORK" : "err.GENERIC");
    } finally {
      setIsBusy(false);
    }
  }

  return (
    <>
      <form ref={form} className="signin" onSubmit={(event) => void goOn(event)} noValidate>
        <p>{t(locale, "account.terms.body")}</p>
        <ConsentBoxes
          locale={locale}
          consents={consents}
          onChange={setConsents}
          legalProblem={problems.legal && t(locale, problems.legal)}
        />
        <button type="submit" disabled={isBusy}>
          {t(locale, "account.terms.continue")}
        </button>
      </form>
      {isUnderAgeNoticeShown && <UnderAgeNotice locale={locale} onBrowse={onBrowse} />}
      {problem !== null && (
        <p role="alert" className="error">
          {t(locale, problem)}
        </p>
      )}
    </>
  );
}
