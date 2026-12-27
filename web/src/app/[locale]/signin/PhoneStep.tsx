"use client";

import type { FormEvent } from "react";
import { t, type CopyKey, type Locale } from "@/lib/i18n";
import { ConsentBoxes, UnderAgeNotice, type Consents } from "./ConsentBoxes";
import { NOTICE_ID, type InvalidField } from "./sign-in-errors";

type PhoneStepProps = {
  locale: Locale;
  mobile: string;
  onMobileChange: (mobile: string) => void;
  consents: Consents;
  onConsentsChange: (consents: Consents) => void;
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
  const { locale } = props;
  const text = (key: CopyKey) => t(locale, key);
  const isMobileInvalid = props.invalidField === "mobile";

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
        <ConsentBoxes
          locale={locale}
          consents={props.consents}
          onChange={props.onConsentsChange}
          isLegalInvalid={props.invalidField === "legal"}
        />
        <button type="submit" disabled={props.isBusy || props.waitSeconds > 0}>
          {text("signin.sendCode")}
        </button>
      </form>
      {props.isUnderAgeNoticeShown && <UnderAgeNotice locale={locale} onBrowse={props.onBrowse} />}
    </>
  );
}
