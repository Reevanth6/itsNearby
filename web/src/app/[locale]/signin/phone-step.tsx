"use client";

import type { FormEvent } from "react";
import { t, type CopyKey, type Locale } from "@/lib/i18n";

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
  /** The notice below the form, when one is shown. */
  describedBy?: string;
  isInvalid: boolean;
};

/** SCR-MC-18 step 1: +91 mobile, Terms and Privacy Notice, 18 or older. */
export function PhoneStep(props: PhoneStepProps) {
  const { locale, consents, onConsentsChange } = props;
  const text = (key: CopyKey) => t(locale, key);

  return (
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
          aria-describedby={
            props.describedBy ? `signin-country ${props.describedBy}` : "signin-country"
          }
          aria-invalid={props.isInvalid}
        />
      </div>
      <label className="check">
        <input
          type="checkbox"
          checked={consents.acceptsLegal}
          onChange={(event) =>
            onConsentsChange({ ...consents, acceptsLegal: event.target.checked })
          }
        />
        {text("signin.consent.legal")}
      </label>
      {/* LEG-04: the current versions open in a new tab, so the form keeps what was typed. */}
      <p className="muted">
        <a href={`/${locale}/legal/terms`} target="_blank" rel="noopener noreferrer">
          {text("signin.link.terms")}
        </a>
        {" · "}
        <a href={`/${locale}/legal/privacy`} target="_blank" rel="noopener noreferrer">
          {text("signin.link.privacy")}
        </a>
      </p>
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
  );
}
