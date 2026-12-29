"use client";

import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import { FormField } from "@/components/FormField";
import { ApiError } from "@/lib/auth";
import { confirm, enrol, type Enrolment } from "@/lib/staff-factor";
import { grantStepUp, startStepUp } from "@/lib/step-up";
import { CodeForm } from "./CodeForm";
import { FACTOR_MESSAGES, stepUpMessage } from "./factor-messages";
import { QrCode } from "./QrCode";

// ST-091 (design §4, security review S-1 and S-3): set up an authenticator app. The one-time
// set-up code from an admin and a WhatsApp code to the account's phone come first; the key is then
// shown once, as a QR code and as text, and the app's first code finishes the set-up.

/** What the API said: of the set-up code, of the phone number, or of the request itself. */
type Said = { field: "code" | "mobile" | null; text: string };

type Step =
  | { name: "start"; said: Said | null; enrolmentCode: string }
  | { name: "message"; challengeId: string; maskedPhone: string; enrolmentCode: string }
  | { name: "scan"; enrolment: Enrolment };

type AuthenticatorSetupProps = { onVerified: () => void };

export function AuthenticatorSetup({ onVerified }: AuthenticatorSetupProps) {
  const [step, setStep] = useState<Step>({ name: "start", said: null, enrolmentCode: "" });

  switch (step.name) {
    case "start":
      return (
        <StartForm
          initiallySaid={step.said}
          initialCode={step.enrolmentCode}
          onStarted={(challengeId, maskedPhone, enrolmentCode) =>
            setStep({ name: "message", challengeId, maskedPhone, enrolmentCode })
          }
        />
      );
    case "message":
      return (
        <>
          <StepHeading>Enter the WhatsApp code</StepHeading>
          <p>We sent a WhatsApp code to {step.maskedPhone}.</p>
          <CodeForm
            label="WhatsApp code"
            submitLabel="Continue"
            autoComplete="one-time-code"
            onSubmit={async (code) => {
              let stepUpToken: string;
              try {
                stepUpToken = await grantStepUp(step.challengeId, code, "ADMIN_ACTION");
              } catch (error) {
                return stepUpMessage(error);
              }
              const outcome = await enrol(step.enrolmentCode, stepUpToken);
              if (outcome.status === "started")
                setStep({ name: "scan", enrolment: outcome.enrolment });
              else
                setStep({
                  name: "start",
                  said: {
                    field: outcome.status === "enrolment-code-invalid" ? "code" : null,
                    text: FACTOR_MESSAGES[outcome.status],
                  },
                  enrolmentCode: step.enrolmentCode,
                });
              return null;
            }}
          />
          <p>
            No message, or the wrong number?{" "}
            <button
              type="button"
              className="link"
              onClick={() =>
                setStep({ name: "start", said: null, enrolmentCode: step.enrolmentCode })
              }
            >
              Start again
            </button>
          </p>
        </>
      );
    case "scan":
      return <ScanStep enrolment={step.enrolment} onVerified={onVerified} />;
  }
}

/** Each step's heading takes focus when the step appears, so a screen reader says where it is. */
function StepHeading({ children }: { children: string }) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), []);
  return (
    <h3 ref={heading} tabIndex={-1}>
      {children}
    </h3>
  );
}

type StartFormProps = {
  initiallySaid: Said | null;
  initialCode: string;
  onStarted: (challengeId: string, maskedPhone: string, enrolmentCode: string) => void;
};

function StartForm({ initiallySaid, initialCode, onStarted }: StartFormProps) {
  const codeId = useId();
  const phoneId = useId();
  const [enrolmentCode, setEnrolmentCode] = useState(initialCode);
  const [mobile, setMobile] = useState("");
  const [said, setSaid] = useState(initiallySaid);
  const [isSending, setIsSending] = useState(false);
  const saidOf = (field: Said["field"]) => (said?.field === field ? said.text : undefined);
  /** What was said of a field goes when the field is edited (BUG-050). */
  const edited = (field: Said["field"]) => {
    if (said?.field === field) setSaid(null);
  };

  async function submit(event: FormEvent) {
    event.preventDefault();
    setIsSending(true);
    setSaid(null);
    try {
      const challenge = await startStepUp("ADMIN_ACTION", "en", mobile);
      onStarted(challenge.challengeId, challenge.maskedPhone, enrolmentCode);
    } catch (failure) {
      const isWrongNumber = failure instanceof ApiError && failure.code === "forbidden";
      setSaid({ field: isWrongNumber ? "mobile" : null, text: stepUpMessage(failure) });
      setIsSending(false);
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)}>
      <StepHeading>Your set-up code</StepHeading>
      <p>
        An admin gives you a one-time set-up code in person or by phone. It works once, for 24
        hours.
      </p>
      <FormField id={codeId} label="Set-up code" problem={saidOf("code")} isAlert>
        {(control) => (
          <input
            {...control}
            value={enrolmentCode}
            onChange={(event) => {
              setEnrolmentCode(event.target.value);
              edited("code");
            }}
            autoComplete="off"
            spellCheck={false}
            required
          />
        )}
      </FormField>
      <FormField
        id={phoneId}
        label="Your mobile number (10 digits, for a WhatsApp code)"
        problem={saidOf("mobile")}
        isAlert
      >
        {(control) => (
          <input
            {...control}
            value={mobile}
            onChange={(event) => {
              setMobile(nationalNumber(event.target.value));
              edited("mobile");
            }}
            inputMode="numeric"
            autoComplete="tel-national"
            required
          />
        )}
      </FormField>
      <button type="submit" disabled={isSending || mobile.length !== 10 || enrolmentCode === ""}>
        Send WhatsApp code
      </button>
      {saidOf(null) !== undefined && (
        <p className="error" role="alert">
          {saidOf(null)}
        </p>
      )}
    </form>
  );
}

/** The 10 digits, also when the number is pasted with +91 or 91 in front. */
function nationalNumber(typed: string): string {
  const digits = typed.replace(/\D/g, "");
  return (digits.length > 10 && digits.startsWith("91") ? digits.slice(2) : digits).slice(0, 10);
}

type ScanStepProps = { enrolment: Enrolment; onVerified: () => void };

function ScanStep({ enrolment, onVerified }: ScanStepProps) {
  const [copied, setCopied] = useState("");

  async function copyKey() {
    try {
      await navigator.clipboard.writeText(enrolment.secret);
      setCopied("Key copied.");
    } catch {
      setCopied("Couldn't copy. Select the key and copy it instead.");
    }
  }

  // Groups of four are easier to type into an app by hand.
  const groupedKey = enrolment.secret.match(/.{1,4}/g)?.join(" ") ?? enrolment.secret;
  return (
    <>
      <StepHeading>Scan the code</StepHeading>
      <p>
        Scan this code with your authenticator app (for example Google Authenticator or Microsoft
        Authenticator). It is shown only now: don&apos;t screenshot or share it.
      </p>
      <QrCode value={enrolment.otpauthUri} label="QR code for your authenticator app" />
      <p>
        Can&apos;t scan? Enter this key in the app: <code translate="no">{groupedKey}</code>{" "}
        <button type="button" onClick={() => void copyKey()}>
          Copy key
        </button>
      </p>
      <p role="status">{copied}</p>
      <CodeForm
        label="Code from the app"
        submitLabel="Finish set-up"
        autoComplete="off"
        onSubmit={async (code) => {
          const outcome = await confirm(code);
          if (outcome.status === "verified") {
            onVerified();
            return null;
          }
          return FACTOR_MESSAGES[outcome.status];
        }}
      />
    </>
  );
}
