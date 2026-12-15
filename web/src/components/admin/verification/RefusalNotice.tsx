import Link from "next/link";
import { signInHref } from "@/lib/returnTo";
import { authenticatorHref } from "@/lib/staff-factor";
import type { Refusal } from "@/lib/verification-api";
import { REFUSAL_TEXT } from "./labels";

type Props = { refusal: Refusal; returnTo: string; onRetry?: () => void };

/** A refused read, with the way forward: sign in, the authenticator, or try again. */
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
      {refusal === "unavailable" && onRetry !== undefined && (
        <>
          {" "}
          <button type="button" onClick={onRetry}>
            Try again
          </button>
        </>
      )}
    </p>
  );
}
