"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import {
  ApiError,
  recordRequiredConsents,
  resendChallenge,
  startChallenge,
  verifyCode,
  type Challenge,
} from "@/lib/auth";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";

// SCR-WC-12 / SCR-MC-18 OTP sign-in. Step 1: +91 mobile, Terms/Privacy and 18+ (LEG-02, LEG-04). Step 2: the
// 6-digit code. Afterwards the user goes back to where they came from, query included (ADR-12).

const MOBILE = /^[6-9]\d{9}$/;
const CODE = /^\d{6}$/;
const RESEND_AFTER_SECONDS = 30; // SCR-MC-18 (OD-05)
const MAX_ATTEMPTS = 5; // per code (ID-02, DB-01.1); the API locks the code after the fifth wrong try
const DEFAULT_WAIT_SECONDS = 60; // a 429 without Retry-After

type Notice = { key: CopyKey; values?: Record<string, number>; tone: "error" | "info" };

const error = (key: CopyKey, values?: Record<string, number>): Notice => ({
  key,
  values,
  tone: "error",
});

export function SignInForm({ locale, returnTo }: { locale: Locale; returnTo: string }) {
  const router = useRouter();
  const [mobile, setMobile] = useState("");
  const [acceptsLegal, setAcceptsLegal] = useState(false);
  const [isAdult, setIsAdult] = useState(false);
  const [underAge, setUnderAge] = useState(false);
  const [challenge, setChallenge] = useState<Challenge | null>(null);
  const [code, setCode] = useState("");
  const [wrongCodes, setWrongCodes] = useState(0);
  const [spent, setSpent] = useState(false); // this code can't be checked or resent any more
  const [signedIn, setSignedIn] = useState(false); // the code worked; only recording consents is left
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [resendIn, setResendIn] = useState(0);
  const [waitIn, setWaitIn] = useState(0);

  const ticking = resendIn > 0 || waitIn > 0;
  useEffect(() => {
    if (!ticking) return;
    const timer = setInterval(() => {
      setResendIn((seconds) => Math.max(0, seconds - 1));
      setWaitIn((seconds) => Math.max(0, seconds - 1));
    }, 1000);
    return () => clearInterval(timer);
  }, [ticking]);

  const text = (key: CopyKey) => t(locale, key);

  function fail(problem: unknown, step: "phone" | "code"): void {
    const apiError = problem instanceof ApiError ? problem : new ApiError(0, "unknown", null);
    switch (apiError.code) {
      case "rate_limited":
        setWaitIn(apiError.retryAfterSeconds ?? DEFAULT_WAIT_SECONDS);
        return setNotice(error("err.OTP_RATE_LIMITED"));
      case "dependency_unavailable":
        return setNotice(error("err.OTP_DELIVERY_FAILED"));
      case "validation_failed":
        return setNotice(
          error(step === "phone" ? "signin.phone.invalid" : "signin.code.invalidFormat"),
        );
      case "otp_invalid": {
        const left = MAX_ATTEMPTS - wrongCodes - 1;
        setWrongCodes(wrongCodes + 1);
        if (left > 0) return setNotice(error("err.OTP_INVALID", { n: left }));
        setSpent(true);
        return setNotice(error("err.OTP_ATTEMPTS_USED"));
      }
      case "otp_expired":
      case "otp_already_used":
      case "not_found":
      case "invalid_state_transition":
        setSpent(true);
        return setNotice(error("err.OTP_EXPIRED"));
      case "forbidden":
        return setNotice(error("err.ACCOUNT_UNAVAILABLE"));
      case "network":
        return setNotice(error("err.NETWORK"));
      default:
        return setNotice(error("err.GENERIC"));
    }
  }

  async function run(step: "phone" | "code", work: () => Promise<void>): Promise<void> {
    setBusy(true);
    try {
      await work();
    } catch (problem) {
      fail(problem, step);
    } finally {
      setBusy(false);
    }
  }

  async function newCode(): Promise<void> {
    setChallenge(await startChallenge(mobile, locale));
    setCode("");
    setWrongCodes(0);
    setSpent(false);
    setResendIn(RESEND_AFTER_SECONDS);
  }

  async function send(event: FormEvent): Promise<void> {
    event.preventDefault();
    setUnderAge(false);
    if (!MOBILE.test(mobile)) return setNotice(error("signin.phone.invalid"));
    if (!acceptsLegal) return setNotice(error("signin.consent.legalRequired"));
    if (!isAdult) {
      // LEG-02: under-18s stay guests; no code is sent.
      setNotice(null);
      return setUnderAge(true);
    }
    setNotice(null);
    await run("phone", newCode);
  }

  async function verify(event: FormEvent, current: Challenge): Promise<void> {
    event.preventDefault();
    if (!signedIn && !CODE.test(code)) return setNotice(error("signin.code.invalidFormat"));
    setNotice(null);
    await run("code", async () => {
      if (!signedIn) {
        await verifyCode(current.challengeId, code);
        setSignedIn(true);
      }
      // ID-02.0: the gate needs these before any signed-in feature works; a retry only repeats this step.
      await recordRequiredConsents();
      router.replace(returnTo);
    });
  }

  async function resend(current: Challenge): Promise<void> {
    setNotice(null);
    await run("code", async () => {
      if (spent) await newCode();
      else {
        await resendChallenge(current.challengeId, locale);
        setResendIn(RESEND_AFTER_SECONDS);
      }
      setNotice({ key: "signin.resent", tone: "info" });
    });
  }

  function changeNumber(): void {
    setChallenge(null);
    setSignedIn(false);
    setNotice(null);
  }

  function noticeText(): string | null {
    if (!notice) return null;
    // The rate-limit message counts down from Retry-After and goes away at zero.
    if (notice.key === "err.OTP_RATE_LIMITED")
      return waitIn > 0 ? format(text(notice.key), { seconds: waitIn }) : null;
    return format(text(notice.key), notice.values ?? {});
  }

  const message = noticeText();

  return (
    <>
      {challenge ? (
        <form className="signin" onSubmit={(event) => void verify(event, challenge)} noValidate>
          <p>{format(text("signin.code.sentTo"), { phone: challenge.maskedPhone })}</p>
          <label htmlFor="signin-code">{text("signin.code.label")}</label>
          <input
            id="signin-code"
            name="code"
            value={code}
            onChange={(event) => setCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
            inputMode="numeric"
            autoComplete="one-time-code"
            autoFocus
          />
          <button type="submit" disabled={busy || waitIn > 0 || (spent && !signedIn)}>
            {text("signin.verify")}
          </button>
          <button
            type="button"
            className="secondary"
            onClick={() => void resend(challenge)}
            disabled={busy || waitIn > 0 || (!spent && resendIn > 0)}
          >
            {spent
              ? text("signin.newCode")
              : resendIn > 0
                ? format(text("signin.resendIn"), { seconds: resendIn })
                : text("signin.resend")}
          </button>
          <button type="button" className="secondary" onClick={changeNumber} disabled={busy}>
            {text("signin.changeNumber")}
          </button>
        </form>
      ) : (
        <form className="signin" onSubmit={(event) => void send(event)} noValidate>
          <p>{text("signin.intro")}</p>
          <label htmlFor="signin-mobile">{text("signin.phone.label")}</label>
          <div className="phone">
            <span id="signin-country">+91</span>
            <input
              id="signin-mobile"
              name="mobile"
              type="tel"
              value={mobile}
              // Pasted "+91 98450 12345" keeps its last 10 digits.
              onChange={(event) => setMobile(event.target.value.replace(/\D/g, "").slice(-10))}
              inputMode="numeric"
              autoComplete="tel-national"
              aria-describedby="signin-country"
            />
          </div>
          <label className="check">
            <input
              type="checkbox"
              checked={acceptsLegal}
              onChange={(event) => setAcceptsLegal(event.target.checked)}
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
              checked={isAdult}
              onChange={(event) => setIsAdult(event.target.checked)}
            />
            {text("signin.consent.age")}
          </label>
          <button type="submit" disabled={busy || waitIn > 0}>
            {text("signin.sendCode")}
          </button>
        </form>
      )}
      {underAge && (
        <p role="status">
          {text("signin.consent.ageRequired")}{" "}
          <Link href={`/${locale}`}>{text("signin.browse")}</Link>
        </p>
      )}
      {message && notice && (
        <p role={notice.tone === "error" ? "alert" : "status"} className={notice.tone}>
          {message}
        </p>
      )}
    </>
  );
}
