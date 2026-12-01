"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import {
  recordRequiredConsents,
  resendChallenge,
  signOut,
  startChallenge,
  verifyCode,
  type Challenge,
} from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";
import { CodeStep } from "./code-step";
import { PhoneStep, type PhoneConsents } from "./phone-step";
import { errorNotice, explain, noticeToShow, type Action, type Notice } from "./sign-in-errors";
import { secondsUntil, useCountdown } from "./use-countdown";

// SCR-WC-12 / SCR-MC-18 OTP sign-in. Step 1: +91 mobile, Terms/Privacy and 18+ (LEG-02, LEG-04). Step 2: the
// 6-digit code. Afterwards the user goes back to where they came from, query included (ADR-12).

const MOBILE = /^[6-9]\d{9}$/;
const CODE = /^\d{6}$/;
const NOTICE_ID = "signin-notice";

export function SignInForm({ locale, returnTo }: { locale: Locale; returnTo: string }) {
  const router = useRouter();
  const [mobile, setMobile] = useState("");
  const [consents, setConsents] = useState<PhoneConsents>({ acceptsLegal: false, isAdult: false });
  const [isUnderAgeNoticeShown, setIsUnderAgeNoticeShown] = useState(false);
  const [challenge, setChallenge] = useState<Challenge | null>(null);
  const [code, setCode] = useState("");
  const [wrongCodes, setWrongCodes] = useState(0);
  const [isSpent, setIsSpent] = useState(false);
  const [isVerified, setIsVerified] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [notice, setNotice] = useState<Notice | null>(null);
  // Each request has its own limit (03 §4.3): a resend limit must not stop the user entering the code they have.
  const sendWait = useCountdown();
  const resendWait = useCountdown();
  const verifyWait = useCountdown();
  const waits: Record<Action, typeof sendWait> = {
    send: sendWait,
    resend: resendWait,
    verify: verifyWait,
  };

  async function run(action: Action, work: () => Promise<void>): Promise<void> {
    setIsBusy(true);
    try {
      await work();
    } catch (problem) {
      const outcome = explain(problem, action, wrongCodes);
      if (outcome.waitSeconds) waits[action].start(outcome.waitSeconds);
      if (outcome.isWrongCode) setWrongCodes(wrongCodes + 1);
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
    setWrongCodes(0);
    setIsSpent(false);
    resendWait.start(secondsUntil(created.resendAvailableAt));
  }

  async function send(event: FormEvent): Promise<void> {
    event.preventDefault();
    setIsUnderAgeNoticeShown(false);
    if (!MOBILE.test(mobile)) return setNotice(errorNotice("signin.phone.invalid"));
    if (!consents.acceptsLegal) return setNotice(errorNotice("signin.consent.legalRequired"));
    setNotice(null);
    // LEG-02: under-18s stay guests; no code is sent.
    if (!consents.isAdult) return setIsUnderAgeNoticeShown(true);
    await run("send", newCode);
  }

  async function verify(event: FormEvent, current: Challenge): Promise<void> {
    event.preventDefault();
    if (!isVerified && !CODE.test(code)) return setNotice(errorNotice("signin.code.invalidFormat"));
    setNotice(null);
    await run("verify", async () => {
      if (!isVerified) {
        await verifyCode(current.challengeId, code);
        setIsVerified(true);
      }
      // ID-02.0: the gate needs these before any signed-in feature works; a retry only repeats this step.
      await recordRequiredConsents();
      router.replace(returnTo);
    });
  }

  async function resend(current: Challenge): Promise<void> {
    setNotice(null);
    // A spent code needs a new challenge, which counts against the send limits, not the resend ones.
    await run(isSpent ? "send" : "resend", async () => {
      if (isSpent) await newCode();
      else {
        const resent = await resendChallenge(current.challengeId, locale);
        resendWait.start(secondsUntil(resent.resendAvailableAt));
      }
      setNotice({ key: "signin.resent", tone: "info" });
    });
  }

  function changeNumber(): void {
    // A code that worked but whose consents failed left a session open: end it before another number signs in.
    if (isVerified) void signOut();
    setChallenge(null);
    setIsVerified(false);
    setNotice(null);
  }

  const shown = noticeToShow(notice, locale, (action) => waits[action].seconds);
  const describedBy = shown ? NOTICE_ID : undefined;
  const isInvalid = shown?.tone === "error";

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
          verifyWaitSeconds={verifyWait.seconds}
          resendWaitSeconds={resendWait.seconds}
          newCodeWaitSeconds={sendWait.seconds}
          onVerify={(event) => void verify(event, challenge)}
          onResend={() => void resend(challenge)}
          onChangeNumber={changeNumber}
          describedBy={describedBy}
          isInvalid={isInvalid}
        />
      ) : (
        <PhoneStep
          locale={locale}
          mobile={mobile}
          onMobileChange={setMobile}
          consents={consents}
          onConsentsChange={setConsents}
          isBusy={isBusy}
          waitSeconds={sendWait.seconds}
          onSend={(event) => void send(event)}
          describedBy={describedBy}
          isInvalid={isInvalid}
        />
      )}
      {isUnderAgeNoticeShown && (
        <p role="status">
          {t(locale, "signin.consent.ageRequired")}{" "}
          <Link href={`/${locale}`}>{t(locale, "signin.browse")}</Link>
        </p>
      )}
      {shown && (
        <p id={NOTICE_ID} role={shown.tone === "error" ? "alert" : "status"} className={shown.tone}>
          {shown.text}
        </p>
      )}
    </>
  );
}
