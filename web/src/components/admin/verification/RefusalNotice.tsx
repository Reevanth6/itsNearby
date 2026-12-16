import Link from "next/link";
import { signInHref } from "@/lib/returnTo";
import { authenticatorHref } from "@/lib/staff-factor";
import type { Refusal } from "@/lib/verification-api";
import { REFUSAL_TEXT } from "./labels";

type Props = { refusal: Refusal; returnTo: string; onRetry?: () => void };

/** The refusals a fresh read can cure, and the button that does it. */
const RETRY_LABELS: Partial<Record<Refusal, string>> = {
  unavailable: "Try again",
  changed: "Reload the case",
  "not-a-match": "Reload the case",
};

/**
 * A refused read or action, with the way forward: sign in, the authenticator, try again,
 * or (when the claim changed under a decision, 412) reload the case to decide on what is
 * there now.
 */
export function RefusalNotice({ refusal, returnTo, onRetry }: Props) {
  if (refusal === "signed-out") {
    return (
      <p role="alert">
        <Link href={signInHref("en", returnTo)}>Sign in</Link> to continue.
      </p>
    );
  }
  if (refusal === "factor-required") {
    return (
      <p role="alert">
        <Link href={authenticatorHref(returnTo)}>Enter your authenticator code</Link> to continue.
      </p>
    );
  }
  return (
    <p role="alert">
      {REFUSAL_TEXT[refusal]}
      {RETRY_LABELS[refusal] !== undefined && onRetry !== undefined && (
        <>
          {" "}
          <button type="button" onClick={onRetry}>
            {RETRY_LABELS[refusal]}
          </button>
        </>
      )}
    </p>
  );
}
