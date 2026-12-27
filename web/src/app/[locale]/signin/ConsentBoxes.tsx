"use client";

import Link from "next/link";
import { t, type CopyKey, type Locale } from "@/lib/i18n";
import { NOTICE_ID } from "./sign-in-errors";

/** What the user ticked (LEG-02, LEG-04); recorded as consents once they are signed in. */
export type Consents = { acceptsLegal: boolean; isAdult: boolean };

/** Nothing is ticked for the person (security ST-043 S-3). */
export const NO_CONSENTS: Consents = { acceptsLegal: false, isAdult: false };

type ConsentBoxesProps = {
  locale: Locale;
  consents: Consents;
  onChange: (consents: Consents) => void;
  /** The shown error is about the Terms and the Privacy Notice. */
  isLegalInvalid: boolean;
};

/** SCR-MC-18: Terms and Privacy Notice, and 18 or older. */
export function ConsentBoxes({ locale, consents, onChange, isLegalInvalid }: ConsentBoxesProps) {
  return (
    <>
      <label className="check">
        <input
          type="checkbox"
          checked={consents.acceptsLegal}
          onChange={(event) => onChange({ ...consents, acceptsLegal: event.target.checked })}
          aria-describedby={isLegalInvalid ? NOTICE_ID : undefined}
          aria-invalid={isLegalInvalid}
        />
        <span>
          <LegalConsent locale={locale} />
        </span>
      </label>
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
 * tab, so the form keeps what was typed (LEG-04). A tap on a link doesn't tick the box.
 */
function LegalConsent({ locale }: { locale: Locale }) {
  const link = (path: string, key: CopyKey) => (
    <a key={key} href={`/${locale}/legal/${path}`} target="_blank" rel="noopener noreferrer">
      {t(locale, key)}
    </a>
  );
  return t(locale, "signin.consent.legal")
    .split(/(\{terms\}|\{privacy\})/)
    .map((part) => {
      if (part === "{terms}") return link("terms", "signin.link.terms");
      return part === "{privacy}" ? link("privacy", "signin.link.privacy") : part;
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
