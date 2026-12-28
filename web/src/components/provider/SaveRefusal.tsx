"use client";

import { usePathname } from "next/navigation";
import { tp } from "@/lib/copy-provider";
import { t } from "@/lib/i18n";
import { isConsentsFirst } from "@/lib/missing-consents";
import type { ProviderRefusal } from "@/lib/provider-api";
import { waitText } from "@/lib/wait-text";
import { useProviderLocale } from "./ProviderLocale";
import { SignInLink } from "./ProviderRefusalNotice";

// Why a provider save did nothing (ST-053 slice b; design §12 common states): the profile and the
// operational status say it the same way. Typed values stay in the form (M5).

/**
 * Why a save did nothing; a field problem is shown under its field instead. A business suspended
 * or closed since it was read (422) is a change made elsewhere: the reload shows its state.
 */
export function SaveRefusal({
  refusal,
  onReload,
}: {
  refusal: ProviderRefusal | null;
  onReload: () => void;
}) {
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  if (refusal === null) return null;
  if (isConsentsFirst(refusal)) return <p role="alert">{t(locale, "account.terms.tryAgain")}</p>;
  switch (refusal.status) {
    case "invalid":
      // A 400 without errors[] names no field, so it is said here rather than dropped.
      return refusal.fields.length > 0 ? null : <p role="alert">{t(locale, "err.GENERIC")}</p>;
    case "conflict":
    case "not-allowed":
      return (
        <div role="alert">
          <p>{tp(locale, "wp.common.changedElsewhere")}</p>
          <button type="button" onClick={onReload}>
            {tp(locale, "wp.common.reloadLatest")}
          </button>
        </div>
      );
    case "signed-out":
      return (
        <div role="alert">
          <p>{tp(locale, "wp.common.signedOut")}</p>
          <SignInLink returnTo={pathname} />
        </div>
      );
    case "rate-limited":
      // Without a Retry-After the wait isn't known, so none is made up (UX §26 U22).
      return (
        <p role="alert">
          {refusal.retryAfterSeconds === null
            ? tp(locale, "wp.common.tryLater")
            : tp(locale, "wp.common.tryAgainIn", {
                time: waitText(refusal.retryAfterSeconds, locale),
              })}
        </p>
      );
    case "not-found":
      return <p role="alert">{tp(locale, "wp.common.noAccess")}</p>;
    default:
      return <p role="alert">{t(locale, "err.NETWORK")}</p>;
  }
}
