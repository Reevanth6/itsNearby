"use client";

import Link from "next/link";
import { FieldError } from "@/components/FieldError";
import { t, type CopyKey, type Locale } from "@/lib/i18n";

/** What the user ticked (LEG-02, LEG-04); recorded as consents once they are signed in. */
export type Consents = { acceptsLegal: boolean; isAdult: boolean };

/** Nothing is ticked for the person (security ST-043 S-3). */
export const NO_CONSENTS: Consents = { acceptsLegal: false, isAdult: false };

type ConsentBoxesProps = {
  locale: Locale;
  consents: Consents;
  onChange: (consents: Consents) => void;
  /** What is wrong with the Terms and the Privacy Notice, if anything is. */
  legalProblem?: string;
};

/** SCR-MC-18: Terms and Privacy Notice, and 18 or older. */
export function ConsentBoxes({ locale, consents, onChange, legalProblem }: ConsentBoxesProps) {
  const isLegalMissing = legalProblem !== undefined;
  return (
    <>
      <label className="check">
        <input
          type="checkbox"
          checked={consents.acceptsLegal}
          onChange={(event) => onChange({ ...consents, acceptsLegal: event.target.checked })}
          aria-describedby={isLegalMissing ? "signin-legal-error" : undefined}
          aria-invalid={isLegalMissing}
        />
        <span>
          <LegalConsent locale={locale} />
        </span>
      </label>
      <FieldError id="signin-legal-error">{legalProblem}</FieldError>
      <label className="check">
        <input
          type="checkbox"
          checked={consents.isAdult}
          onChange={(event) => onChange({ ...consents, isAdult: event.target.checked })}
        />
        {t(locale, "signin.consent.age")}
      </label>
    </>
  );
}

/**
 * "I accept the Terms of Use and the Privacy Notice", each a link to its current version in a new
 * tab, so the form keeps what was typed (LEG-04). The pages are in English alone (DEC-047). A tap
 * on a link doesn't tick the box.
 */
function LegalConsent({ locale }: { locale: Locale }) {
  const link = (path: string, key: CopyKey) => (
    <a key={key} href={`/en/legal/${path}`} hrefLang="en" target="_blank" rel="noopener noreferrer">
      {t(locale, key)}
    </a>
  );
  return t(locale, "signin.consent.legal")
    .split(/(\{terms\}|\{privacy\})/)
    .map((part) => {
      if (part === "{terms}") return link("terms", "legal.terms");
      return part === "{privacy}" ? link("privacy", "legal.privacy") : part;
    });
}

/** LEG-02: they didn't confirm 18 or older, so they go on as a guest does: to search and look. */
export function UnderAgeNotice({ locale, onBrowse }: { locale: Locale; onBrowse?: () => void }) {
  return (
    <p role="status">
      {t(locale, "signin.consent.ageRequired")}{" "}
      {onBrowse === undefined ? (
        <Link href={`/${locale}`}>{t(locale, "signin.browse")}</Link>
      ) : (
        <button type="button" className="link" onClick={onBrowse}>
          {t(locale, "signin.browse")}
        </button>
      )}
    </p>
  );
}
