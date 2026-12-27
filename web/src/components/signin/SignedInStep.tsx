"use client";

import { useEffect, useState } from "react";
import { t, type Locale } from "@/lib/i18n";
import { hasRequiredConsents } from "@/lib/required-consents";
import { ConsentStep } from "./ConsentStep";

type SignedInStepProps = {
  locale: Locale;
  userId: string;
  /** On to where the person was going; one identity while the sheet is open. */
  onGiven: () => void;
  onBrowse: () => void;
};

/**
 * What the sheet shows someone who is signed in already (BUG-038). The API answers them as a guest
 * while consents are missing (ADR-12, DEC-006), so it asks for those; when none is, the page was
 * drawn before the session was known, and they go straight on.
 */
export function SignedInStep({ locale, userId, onGiven, onBrowse }: SignedInStepProps) {
  const [isAsked, setIsAsked] = useState(false);
  useEffect(() => {
    const leaving = new AbortController();
    const { signal } = leaving;
    const isComplete = hasRequiredConsents({ signal, userId }).catch(() => false); // ask anyway
    void isComplete.then((hasThemAll) => {
      if (signal.aborted) return;
      if (hasThemAll) onGiven();
      else setIsAsked(true);
    });
    return () => leaving.abort();
  }, [userId, onGiven]);

  if (!isAsked) return <p role="status">{t(locale, "account.loading")}</p>;
  return <ConsentStep locale={locale} userId={userId} onGiven={onGiven} onBrowse={onBrowse} />;
}
