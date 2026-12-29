"use client";

import { useEffect, useState, type FormEvent } from "react";
import { resendChallenge, type Challenge } from "@/lib/auth";
import type { Locale } from "@/lib/i18n";
import {
  explain,
  fieldError,
  noticeToShow,
  saidOf,
  type InvalidField,
  type Notice,
  type ShownNotice,
  type SignInRequest,
} from "./sign-in-errors";
import { secondsUntil, useRequestCountdowns } from "./use-countdown";

const CODE = /^\d{6}$/;

/**
 * A 6-digit code from the phone (SCR-MC-18 step 2): its tries, its limits and a new one. For
 * signing in and for what a signed-in person confirms with a code (ST-115). `send` starts a
 * challenge; `first` is one already on its way.
 */
export function useOneTimeCode(
  locale: Locale,
  send: () => Promise<Challenge>,
  first: Challenge | null = null,
) {
  const [challenge, setChallenge] = useState(first);
  const [code, setCode] = useState("");
  const [wrongCodeCount, setWrongCodeCount] = useState(0);
  const [isSpent, setIsSpent] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [notice, setNotice] = useState<Notice | null>(null);
  // Each request has its own limit (03 §4.3): a resend limit must not block the code already sent.
  const countdowns = useRequestCountdowns();
  const startResendWait = countdowns.resend.start;
  useEffect(() => {
    if (first !== null) startResendWait(secondsUntil(first.resendAvailableAt));
  }, [first, startResendWait]);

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

  /** A new try: what was said of the last one goes, a code that is too short once it isn't. */
  function changeCode(typed: string): void {
    setCode(typed);
    const isStillShort = notice?.key === "signin.code.invalidFormat" && !CODE.test(typed);
    if (notice?.field === "code" && !isStillShort) setNotice(null);
  }

  async function newCode(): Promise<void> {
    const created = await send();
    setChallenge(created);
    setCode("");
    setWrongCodeCount(0);
    setIsSpent(false);
    startResendWait(secondsUntil(created.resendAvailableAt));
  }

  /** Checks the code with `work`, or only repeats what comes after it when it was right already. */
  async function verify(
    event: FormEvent,
    isVerified: boolean,
    work: (current: Challenge) => Promise<void>,
  ): Promise<void> {
    event.preventDefault();
    if (!isVerified && !CODE.test(code))
      return setNotice(fieldError("code", "signin.code.invalidFormat"));
    setNotice(null);
    // The form is only there with a challenge.
    await run("verify", () => work(challenge!));
  }

  async function resend(current: Challenge): Promise<void> {
    setNotice(null);
    // A spent code needs a new challenge, which counts against the send limits, not resend's.
    await run(isSpent ? "send" : "resend", async () => {
      if (isSpent) await newCode();
      else {
        const resent = await resendChallenge(current.challengeId, locale);
        startResendWait(secondsUntil(resent.resendAvailableAt));
      }
      setNotice({ key: "signin.resent", tone: "info" });
    });
  }

  const shownNotice = noticeToShow(notice, locale, (request) => countdowns[request].seconds);
  return {
    code,
    isBusy,
    sendWaitSeconds: countdowns.send.seconds,
    /** Ends the wait for a first code, as it was another number's; the API still has its limits. */
    endSendWait: () => countdowns.send.start(0),
    notice: shownNotice,
    setNotice,
    setIsBusy,
    /** Sends the first code, or says why not. */
    start: () => run("send", newCode),
    clear: () => setChallenge(null),
    verify,
    maskedPhone: challenge?.maskedPhone ?? "",
    /** What the code step shows and does; null until a code is on its way. */
    step: challenge && {
      locale,
      code,
      onCodeChange: changeCode,
      isBusy,
      isSpent,
      verifyWaitSeconds: countdowns.verify.seconds,
      resendWaitSeconds: countdowns.resend.seconds,
      newCodeWaitSeconds: countdowns.send.seconds,
      onResend: () => void resend(challenge),
      problem: saidOf("code", shownNotice),
    },
  };
}

type CodeNoticeProps = {
  notice: ShownNotice | null;
  /** The field on the screen: what is wrong with it is said there. */
  field?: InvalidField;
};

/** What went wrong with the request, or that a new code is on its way. */
export function CodeNotice({ notice, field = "code" }: CodeNoticeProps) {
  if (notice === null || notice.field === field) return null;
  return (
    <p role={notice.tone === "error" ? "alert" : "status"} className={notice.tone}>
      {notice.text}
    </p>
  );
}
