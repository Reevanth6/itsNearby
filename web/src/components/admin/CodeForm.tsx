"use client";

import { useId, useState, type FormEvent } from "react";

// ST-091: one six-digit code field, as authenticator apps and WhatsApp show it. The form owns the
// field; the caller decides what the code does and returns the message to show, or null.
// `one-time-code` only for a WhatsApp code: phones offer the last code there, which in an
// authenticator field would be a wrong code that counts towards the lock.

const UNEXPECTED_FAILURE = "Something went wrong. Try again.";

type CodeFormProps = {
  label: string;
  submitLabel: string;
  autoComplete: "one-time-code" | "off";
  onSubmit: (code: string) => Promise<string | null>;
};

export function CodeForm({ label, submitLabel, autoComplete, onSubmit }: CodeFormProps) {
  const fieldId = useId();
  const messageId = useId();
  const [code, setCode] = useState("");
  const [message, setMessage] = useState<string | null>(null);
  const [isSending, setIsSending] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setIsSending(true);
    let next: string | null;
    try {
      next = await onSubmit(code);
    } catch {
      // Never left stuck, whatever the caller does: the code can be sent again.
      next = UNEXPECTED_FAILURE;
    }
    setIsSending(false);
    setMessage(next);
    if (next !== null) setCode("");
  }

  return (
    <form onSubmit={(event) => void submit(event)}>
      <div className="field">
        <label htmlFor={fieldId}>{label}</label>
        <input
          id={fieldId}
          value={code}
          onChange={(event) => setCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
          inputMode="numeric"
          autoComplete={autoComplete}
          pattern="[0-9]{6}"
          required
          aria-invalid={message !== null}
          aria-describedby={message === null ? undefined : messageId}
        />
      </div>
      <button type="submit" disabled={isSending || code.length !== 6}>
        {submitLabel}
      </button>
      {message !== null && (
        <p id={messageId} className="error" role="alert">
          {message}
        </p>
      )}
    </form>
  );
}
