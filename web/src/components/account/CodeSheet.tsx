"use client";

import { useState } from "react";
import { CodeStep } from "@/app/[locale]/signin/CodeStep";
import { CodeNotice, useOneTimeCode } from "@/app/[locale]/signin/use-one-time-code";
import { Sheet } from "@/components/signin/Sheet";
import { ApiError, type Challenge } from "@/lib/auth";
import { format, t, type Locale } from "@/lib/i18n";
import { grantStepUp, startStepUp, type StepUpPurpose } from "@/lib/step-up";

export type CodeSheetPurpose = Exclude<StepUpPurpose, "ADMIN_ACTION">;

type Props = {
  locale: Locale;
  purpose: CodeSheetPurpose;
  /** The code already on its way. */
  challenge: Challenge;
  onToken: (stepUpToken: string) => Promise<void>;
  onClose: () => void;
};

/**
 * Asks for the code over the page and says the one thing it does (ST-115, security review S-7), so
 * nobody can be asked for "the code for your file" and lose their account.
 */
export function CodeSheet({ locale, purpose, challenge, onToken, onClose }: Props) {
  // Kept while what it is for has yet to succeed: a retry then needs no other code.
  const [token, setToken] = useState<string | null>(null);
  const entry = useOneTimeCode(locale, () => startStepUp(purpose, locale), challenge);

  async function confirm({ challengeId }: Challenge): Promise<void> {
    const granted = token ?? (await grantStepUp(challengeId, entry.code, purpose));
    setToken(granted);
    try {
      await onToken(granted);
    } catch (error) {
      if (!(error instanceof ApiError) || error.code !== "step_up_required") throw error;
      // Its token waited too long, or was used (S-7: it works once, for this). Only a new code
      // helps, so the person is told what they are told of a code that expired.
      setToken(null);
      throw new ApiError(error.status, "otp_expired", null);
    }
  }

  return (
    <Sheet
      title={t(locale, "account.code.title")}
      closeLabel={t(locale, "account.code.close")}
      onClose={onClose}
    >
      {entry.step && (
        <CodeStep
          {...entry.step}
          intro={format(t(locale, `account.code.${purpose}`), { phone: entry.maskedPhone })}
          submitLabel={t(locale, `account.code.${purpose}.confirm`)}
          isVerified={token !== null}
          onVerify={(event) => void entry.verify(event, token !== null, confirm)}
        />
      )}
      <CodeNotice notice={entry.notice} />
    </Sheet>
  );
}
