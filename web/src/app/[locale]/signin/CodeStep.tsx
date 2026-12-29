"use client";

import type { FormEvent } from "react";
import { FieldError } from "@/components/FieldError";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";

type CodeStepProps = {
  locale: Locale;
  /** Where the code went, and what it is for. */
  intro: string;
  submitLabel: string;
  code: string;
  onCodeChange: (code: string) => void;
  isBusy: boolean;
  /** The code can no longer be checked or resent; the resend button asks for a new code. */
  isSpent: boolean;
  /** The code worked, and only what comes after it is left. */
  isVerified: boolean;
  verifyWaitSeconds: number;
  resendWaitSeconds: number;
  newCodeWaitSeconds: number;
  onVerify: (event: FormEvent) => void;
  onResend: () => void;
  /** Only when signing in: a signed-in person's code goes to their own phone. */
  onChangeNumber?: () => void;
  /** What is wrong with the code, if anything is. */
  problem?: string;
};

/** SCR-MC-18 step 2: the 6-digit code, resend, change number. */
export function CodeStep(props: CodeStepProps) {
  const { locale, isBusy, isSpent } = props;
  const text = (key: CopyKey) => t(locale, key);
  const isCodeWrong = props.problem !== undefined;
  const resendLabel = isSpent
    ? text("signin.newCode")
    : props.resendWaitSeconds > 0
      ? format(text("signin.resendIn"), { seconds: props.resendWaitSeconds })
      : text("signin.resend");

  return (
    <form className="signin" onSubmit={props.onVerify} noValidate>
      <p>{props.intro}</p>
      <label htmlFor="signin-code">{text("signin.code.label")}</label>
      <input
        id="signin-code"
        // One field drawn as six boxes, so autofill, paste and a screen reader work (ST-097 §3).
        className="code-boxes"
        name="code"
        value={props.code}
        onChange={(event) => props.onCodeChange(event.target.value.replace(/\D/g, "").slice(0, 6))}
        inputMode="numeric"
        autoComplete="one-time-code"
        aria-describedby={isCodeWrong ? "signin-code-error" : undefined}
        aria-invalid={isCodeWrong}
        autoFocus
      />
      <FieldError id="signin-code-error" isAlert>
        {props.problem}
      </FieldError>
      <button
        type="submit"
        disabled={isBusy || props.verifyWaitSeconds > 0 || (isSpent && !props.isVerified)}
      >
        {props.submitLabel}
      </button>
      <button
        type="button"
        className="secondary"
        onClick={props.onResend}
        disabled={isBusy || (isSpent ? props.newCodeWaitSeconds > 0 : props.resendWaitSeconds > 0)}
      >
        {resendLabel}
      </button>
      {props.onChangeNumber && (
        <button
          type="button"
          className="secondary"
          onClick={props.onChangeNumber}
          disabled={isBusy}
        >
          {text("signin.changeNumber")}
        </button>
      )}
    </form>
  );
}
