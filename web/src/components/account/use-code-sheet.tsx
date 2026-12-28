"use client";

import { useState, type ReactNode } from "react";
import { explain, noticeToShow, type Notice } from "@/app/[locale]/signin/sign-in-errors";
import { useCountdown } from "@/app/[locale]/signin/use-countdown";
import type { Challenge } from "@/lib/auth";
import type { Locale } from "@/lib/i18n";
import { startStepUp } from "@/lib/step-up";
import { CodeSheet, type CodeSheetPurpose } from "./CodeSheet";

export type CodeAsker = {
  /** Sends a code to the account's own phone, and asks for it once it is on its way. */
  ask: () => Promise<void>;
  close: () => void;
  /** No code can be asked for: one is being sent, or the API said to wait. */
  isHeld: boolean;
  isOpen: boolean;
  /** Why no code was sent, if so; it goes with the button that asked. */
  notice: ReactNode;
  sheet: ReactNode;
};

/** One thing that needs a code (API-10.6): `onToken` does it, and the sheet closes after it. */
export function useCodeSheet(
  locale: Locale,
  purpose: CodeSheetPurpose,
  onToken: (stepUpToken: string) => Promise<void>,
): CodeAsker {
  const [challenge, setChallenge] = useState<Challenge | null>(null);
  const [isSending, setIsSending] = useState(false);
  const [problem, setProblem] = useState<Notice | null>(null);
  const wait = useCountdown();

  async function ask(): Promise<void> {
    setProblem(null);
    setIsSending(true);
    try {
      setChallenge(await startStepUp(purpose, locale));
    } catch (error) {
      const outcome = explain(error, "send", 0);
      if (outcome.waitSeconds) wait.start(outcome.waitSeconds);
      setProblem(outcome.notice);
    } finally {
      setIsSending(false);
    }
  }

  const close = () => setChallenge(null);
  const shown = noticeToShow(problem, locale, () => wait.seconds);
  return {
    ask,
    close,
    isHeld: isSending || wait.seconds > 0,
    isOpen: challenge !== null,
    notice: shown && (
      <p role="alert" className="error">
        {shown.text}
      </p>
    ),
    sheet: challenge && (
      <CodeSheet
        locale={locale}
        purpose={purpose}
        challenge={challenge}
        onToken={async (token) => {
          await onToken(token);
          close();
        }}
        onClose={close}
      />
    ),
  };
}
