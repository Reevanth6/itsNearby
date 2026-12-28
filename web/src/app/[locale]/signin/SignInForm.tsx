"use client";

import { useState, type FormEvent } from "react";
import { signOut, startChallenge, verifyCode, type Challenge } from "@/lib/auth";
import { format, t, type Locale } from "@/lib/i18n";
import { recordRequiredConsents } from "@/lib/required-consents";
import { CodeStep } from "./CodeStep";
import { NO_CONSENTS } from "./ConsentBoxes";
import { PhoneStep } from "./PhoneStep";
import { fieldError } from "./sign-in-errors";
import { CodeNotice, useOneTimeCode } from "./use-one-time-code";

// SCR-WC-12 / SCR-MC-18 OTP sign-in. Step 1: +91 mobile, Terms/Privacy and 18+ (LEG-02, LEG-04).
// Step 2: the 6-digit code. Then back to where the user came from, query included (ADR-12). The
// sign-in page and the sheet over a page (ST-097d) show the same steps.

const MOBILE = /^[6-9]\d{9}$/;

type SignInFormProps = {
  locale: Locale;
  /** Signed in, with the consents recorded: on to where the person was going. */
  onSignedIn: () => void;
  /** Stays a guest (LEG-02); without it, a link to the home page. */
  onBrowse?: () => void;
};

export function SignInForm({ locale, onSignedIn, onBrowse }: SignInFormProps) {
  const [mobile, setMobile] = useState("");
  const [consents, setConsents] = useState(NO_CONSENTS);
  const [isUnderAgeNoticeShown, setIsUnderAgeNoticeShown] = useState(false);
  const [isVerified, setIsVerified] = useState(false);
  const entry = useOneTimeCode(locale, () => startChallenge(mobile, locale));

  function changeMobile(typed: string): void {
    // BUG-064: a pause of 15 minutes for a mistyped number is not one for the corrected number.
    if (typed !== mobile) entry.endSendWait();
    setMobile(typed);
  }

  async function send(event: FormEvent): Promise<void> {
    event.preventDefault();
    setIsUnderAgeNoticeShown(false);
    if (!MOBILE.test(mobile)) return entry.setNotice(fieldError("mobile", "signin.phone.invalid"));
    if (!consents.acceptsLegal)
      return entry.setNotice(fieldError("legal", "signin.consent.legalRequired"));
    entry.setNotice(null);
    // LEG-02: under-18s stay guests; no code is sent.
    if (!consents.isAdult) return setIsUnderAgeNoticeShown(true);
    await entry.start();
  }

  async function signIn({ challengeId }: Challenge): Promise<void> {
    if (!isVerified) {
      await verifyCode(challengeId, entry.code);
      setIsVerified(true);
    }
    // ID-02.0: the gate needs these before any signed-in feature; a retry repeats only this.
    await recordRequiredConsents();
    onSignedIn();
  }

  async function changeNumber(): Promise<void> {
    // A code that worked but whose consents failed left a session open. End it first, and wait:
    // a late logout reply would otherwise sign out the next number's session (DEC-009).
    if (isVerified) {
      entry.setIsBusy(true);
      await signOut();
      entry.setIsBusy(false);
    }
    entry.clear();
    setIsVerified(false);
    entry.setNotice(null);
  }

  return (
    <>
      {entry.step ? (
        <CodeStep
          {...entry.step}
          intro={format(t(locale, "signin.code.sentTo"), { phone: entry.maskedPhone })}
          submitLabel={t(locale, "signin.verify")}
          isVerified={isVerified}
          onVerify={(event) => void entry.verify(event, isVerified, signIn)}
          onChangeNumber={() => void changeNumber()}
        />
      ) : (
        <PhoneStep
          locale={locale}
          mobile={mobile}
          onMobileChange={changeMobile}
          consents={consents}
          onConsentsChange={setConsents}
          isBusy={entry.isBusy}
          waitSeconds={entry.sendWaitSeconds}
          onSend={(event) => void send(event)}
          invalidField={entry.notice?.field}
          isUnderAgeNoticeShown={isUnderAgeNoticeShown}
          onBrowse={onBrowse}
        />
      )}
      <CodeNotice notice={entry.notice} />
    </>
  );
}
