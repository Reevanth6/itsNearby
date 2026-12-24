"use client";

import Link from "next/link";
import type { FormEvent } from "react";
import { t, type CopyKey, type Locale } from "@/lib/i18n";
import { NOTICE_ID, type InvalidField } from "./sign-in-errors";

/** What the user ticked on step 1 (LEG-02, LEG-04); recorded as consents after the code works. */
export type PhoneConsents = { acceptsLegal: boolean; isAdult: boolean };

type PhoneStepProps = {
  locale: Locale;
  mobile: string;
  onMobileChange: (mobile: string) => void;
  consents: PhoneConsents;
  onConsentsChange: (consents: PhoneConsents) => void;
  isBusy: boolean;
  waitSeconds: number;
  onSend: (event: FormEvent) => void;
  /** The control the shown error is about, if any. */
  invalidField?: InvalidField;
  /** LEG-02: the user didn't confirm 18 or older, so they stay a guest. */
  isUnderAgeNoticeShown: boolean;
  onBrowse?: () => void;
};

/** SCR-MC-18 step 1: +91 mobile, Terms and Privacy Notice, 18 or older. */
export function PhoneStep(props: PhoneStepProps) {
  const { locale, consents, onConsentsChange } = props;
  const text = (key: CopyKey) => t(locale, key);
  const isMobileInvalid = props.invalidField === "mobile";
  const isLegalInvalid = props.invalidField === "legal";

  return (
    <>
      <form className="signin" onSubmit={props.onSend} noValidate>
        <p>{text("signin.intro")}</p>
        <label htmlFor="signin-mobile">{text("signin.phone.label")}</label>
        <div className="phone">
          <span id="signin-country">+91</span>
          <input
            id="signin-mobile"
            name="mobile"
            type="tel"
            value={props.mobile}
            // Pasted "+91 99999 00001" keeps its last 10 digits.
            onChange={(event) =>
              props.onMobileChange(event.target.value.replace(/\D/g, "").slice(-10))
            }
            inputMode="numeric"
            autoComplete="tel-national"
            aria-describedby={isMobileInvalid ? `signin-country ${NOTICE_ID}` : "signin-country"}
            aria-invalid={isMobileInvalid}
          />
        </div>
        <label className="check">
          <input
            type="checkbox"
            checked={consents.acceptsLegal}
            onChange={(event) =>
              onConsentsChange({ ...consents, acceptsLegal: event.target.checked })
            }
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
            onChange={(event) => onConsentsChange({ ...consents, isAdult: event.target.checked })}
          />
          {text("signin.consent.age")}
        </label>
        <button type="submit" disabled={props.isBusy || props.waitSeconds > 0}>
          {text("signin.sendCode")}
        </button>
      </form>
      {props.isUnderAgeNoticeShown && (
        <p role="status">
          {text("signin.consent.ageRequired")}{" "}
          {props.onBrowse === undefined ? (
            <Link href={`/${locale}`}>{text("signin.browse")}</Link>
          ) : (
            <button type="button" className="link" onClick={props.onBrowse}>
              {text("signin.browse")}
            </button>
          )}
        </p>
      )}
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
