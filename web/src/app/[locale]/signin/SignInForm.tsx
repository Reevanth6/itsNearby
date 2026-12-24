"use client";

import { useState, type FormEvent } from "react";
import {
  recordRequiredConsents,
  resendChallenge,
  signOut,
  startChallenge,
  verifyCode,
  type Challenge,
} from "@/lib/auth";
import type { Locale } from "@/lib/i18n";
import { CodeStep } from "./CodeStep";
import { PhoneStep, type PhoneConsents } from "./PhoneStep";
import {
  NOTICE_ID,
  explain,
  fieldError,
  noticeToShow,
  type Notice,
  type SignInRequest,
} from "./sign-in-errors";
import { secondsUntil, useRequestCountdowns } from "./use-countdown";

// SCR-WC-12 / SCR-MC-18 OTP sign-in. Step 1: +91 mobile, Terms/Privacy and 18+ (LEG-02, LEG-04).
// Step 2: the 6-digit code. Then back to where the user came from, query included (ADR-12). The
// sign-in page and the sheet over a page (ST-097d) show the same steps.

const MOBILE = /^[6-9]\d{9}$/;
const CODE = /^\d{6}$/;

type SignInFormProps = {
  locale: Locale;
  /** Signed in, with the consents recorded: on to where the person was going. */
  onSignedIn: () => void;
  /** Stays a guest (LEG-02); without it, a link to the home page. */
  onBrowse?: () => void;
};

export function SignInForm({ locale, onSignedIn, onBrowse }: SignInFormProps) {
  const [mobile, setMobile] = useState("");
  const [consents, setConsents] = useState<PhoneConsents>({ acceptsLegal: false, isAdult: false });
  const [isUnderAgeNoticeShown, setIsUnderAgeNoticeShown] = useState(false);
  const [challenge, setChallenge] = useState<Challenge | null>(null);
  const [code, setCode] = useState("");
  const [wrongCodeCount, setWrongCodeCount] = useState(0);
  const [isSpent, setIsSpent] = useState(false);
  const [isVerified, setIsVerified] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [notice, setNotice] = useState<Notice | null>(null);
  // Each request has its own limit (03 §4.3): a resend limit must not block the code already sent.
  const countdowns = useRequestCountdowns();

  async function run(request: SignInRequest, work: () => Promise<void>): Promise<void> {
    setIsBusy(true);
    try {
      await work();
    } catch (problem) {
      const outcome = explain(problem, request, wrongCodeCount);
      if (outcome.waitSeconds) countdowns[request].start(outcome.waitSeconds);
      if (outcome.isWrongCode) setWrongCodeCount(wrongCodeCount + 1);
      if (outcome.isSpent) setIsSpent(true);
      setNotice(outcome.notice);
    } finally {
      setIsBusy(false);
    }
  }

  async function newCode(): Promise<void> {
    const created = await startChallenge(mobile, locale);
    setChallenge(created);
    setCode("");
    setWrongCodeCount(0);
    setIsSpent(false);
    countdowns.resend.start(secondsUntil(created.resendAvailableAt));
  }

  async function send(event: FormEvent): Promise<void> {
    event.preventDefault();
    setIsUnderAgeNoticeShown(false);
    if (!MOBILE.test(mobile)) return setNotice(fieldError("mobile", "signin.phone.invalid"));
    if (!consents.acceptsLegal)
      return setNotice(fieldError("legal", "signin.consent.legalRequired"));
    setNotice(null);
    // LEG-02: under-18s stay guests; no code is sent.
    if (!consents.isAdult) return setIsUnderAgeNoticeShown(true);
    await run("send", newCode);
  }

  async function verify(event: FormEvent, current: Challenge): Promise<void> {
    event.preventDefault();
    if (!isVerified && !CODE.test(code))
      return setNotice(fieldError("code", "signin.code.invalidFormat"));
    setNotice(null);
    await run("verify", async () => {
      if (!isVerified) {
        await verifyCode(current.challengeId, code);
        setIsVerified(true);
      }
      // ID-02.0: the gate needs these before any signed-in feature; a retry repeats only this.
      await recordRequiredConsents();
      onSignedIn();
    });
  }

  async function resend(current: Challenge): Promise<void> {
    setNotice(null);
    // A spent code needs a new challenge, which counts against the send limits, not resend's.
    await run(isSpent ? "send" : "resend", async () => {
      if (isSpent) await newCode();
      else {
        const resent = await resendChallenge(current.challengeId, locale);
        countdowns.resend.start(secondsUntil(resent.resendAvailableAt));
      }
      setNotice({ key: "signin.resent", tone: "info" });
    });
  }

  async function changeNumber(): Promise<void> {
    // A code that worked but whose consents failed left a session open. End it first, and wait:
    // a late logout reply would otherwise sign out the next number's session (DEC-009).
    if (isVerified) {
      setIsBusy(true);
      await signOut();
      setIsBusy(false);
    }
    setChallenge(null);
    setIsVerified(false);
    setNotice(null);
  }

  const shownNotice = noticeToShow(notice, locale, (request) => countdowns[request].seconds);

  return (
    <>
      {challenge ? (
        <CodeStep
          locale={locale}
          challenge={challenge}
          code={code}
          onCodeChange={setCode}
          isBusy={isBusy}
          isSpent={isSpent}
          isVerified={isVerified}
          verifyWaitSeconds={countdowns.verify.seconds}
          resendWaitSeconds={countdowns.resend.seconds}
          newCodeWaitSeconds={countdowns.send.seconds}
          onVerify={(event) => void verify(event, challenge)}
          onResend={() => void resend(challenge)}
          onChangeNumber={() => void changeNumber()}
          invalidField={shownNotice?.field}
        />
      ) : (
        <PhoneStep
          locale={locale}
          mobile={mobile}
          onMobileChange={setMobile}
          consents={consents}
          onConsentsChange={setConsents}
          isBusy={isBusy}
          waitSeconds={countdowns.send.seconds}
          onSend={(event) => void send(event)}
          invalidField={shownNotice?.field}
          isUnderAgeNoticeShown={isUnderAgeNoticeShown}
          onBrowse={onBrowse}
        />
      )}
      {shownNotice && (
        <p
          id={NOTICE_ID}
          role={shownNotice.tone === "error" ? "alert" : "status"}
          className={shownNotice.tone}
        >
          {shownNotice.text}
        </p>
      )}
    </>
  );
}
