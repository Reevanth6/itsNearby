import Link from "next/link";
import type { GrievanceRefusal } from "@/lib/grievance-admin-api";
import { signInHref } from "@/lib/returnTo";
import { authenticatorHref } from "@/lib/staff-factor";
import { GRIEVANCE_REFUSAL_TEXT } from "./labels";

type Props = { refusal: GrievanceRefusal; returnTo: string; onRetry?: () => void };

/** The refusals a fresh read can cure. */
const RETRY_LABELS: Partial<Record<GrievanceRefusal, string>> = {
  unavailable: "Try again",
  changed: "Reload the ticket",
  "not-now": "Reload the ticket",
};

/** A refused read or action, with the way forward: sign in, the authenticator, or reload. */
export function GrievanceRefusalNotice({ refusal, returnTo, onRetry }: Props) {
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
  const retryLabel = RETRY_LABELS[refusal];
  return (
    <p role="alert">
      {GRIEVANCE_REFUSAL_TEXT[refusal]}
      {retryLabel !== undefined && onRetry !== undefined && (
        <>
          {" "}
          <button type="button" onClick={onRetry}>
            {retryLabel}
          </button>
        </>
      )}
    </p>
  );
}
