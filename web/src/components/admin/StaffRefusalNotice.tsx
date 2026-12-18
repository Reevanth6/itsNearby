import Link from "next/link";
import { signInHref } from "@/lib/returnTo";
import { authenticatorHref } from "@/lib/staff-factor";

type Props<R extends string> = {
  refusal: R;
  returnTo: string;
  /** What each refusal means on this page, in the words of the thing being decided (UX §29). */
  texts: Readonly<Record<R, string>>;
  /** The refusals a fresh read can cure, and the button's words for that page. */
  retryLabels: Readonly<Partial<Record<R, string>>>;
  onRetry?: () => void;
};

/**
 * A refused read or action in the staff console, with the way forward: sign in, the authenticator,
 * or the page's own retry (try again, reload what changed). Each page brings its own copy, so a
 * branch page never speaks of claims (ST-051 slice 5, UX §29).
 */
export function StaffRefusalNotice<R extends string>({
  refusal,
  returnTo,
  texts,
  retryLabels,
  onRetry,
}: Props<R>) {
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
  const retryLabel = retryLabels[refusal];
  return (
    <p role="alert">
      {texts[refusal]}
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
