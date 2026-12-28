"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { CATEGORY_CLOSED } from "@/lib/category-closed";
import type { ClaimsRefusal } from "@/lib/claims-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { t } from "@/lib/i18n";
import { isConsentsFirst } from "@/lib/missing-consents";
import { waitText } from "@/lib/wait-text";
import { PROVIDER_HOME_PATH } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { SupportLink } from "../ProviderParts";
import { SignInLink } from "../ProviderRefusalNotice";

// Why a claim action or an onboarding step did nothing (ST-053 slice f; design §12, UX U44):
// each refusal code has its line. What was typed stays in the form (M5).

/** A refused code's line, and whether it also points at support (U31) or at the claims (U59). */
export type CodeLine = { key: ProviderCopyKey; withSupport?: boolean; withClaims?: boolean };

type Props = {
  refusal: ClaimsRefusal | null;
  /** The lines for this action's codes; any other code means the claim changed (§27.3). */
  codes?: Readonly<Record<string, CodeLine>>;
  /** The fields the form shows its own errors under; a field error elsewhere is said here. */
  formFields?: readonly string[];
  /** Reads the claim again. Onboarding has no claim yet, so there any other code is general. */
  onReload?: () => void;
};

export function ClaimsRefusalLine({ refusal, codes = {}, formFields = [], onReload }: Props) {
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  if (refusal === null) return null;
  if (isConsentsFirst(refusal)) return <p role="alert">{t(locale, "account.terms.tryAgain")}</p>;
  switch (refusal.status) {
    case "refused": {
      const line = codes[refusal.code];
      if (line !== undefined) {
        return (
          <div role="alert">
            <p>{tp(locale, line.key)}</p>
            {line.withSupport === true && <SupportLink />}
            {line.withClaims === true && (
              <Link href={PROVIDER_HOME_PATH}>{tp(locale, "wp.claim.seeClaims")}</Link>
            )}
          </div>
        );
      }
      if (onReload === undefined) return <p role="alert">{t(locale, "err.GENERIC")}</p>;
      return (
        <div role="alert">
          <p>{tp(locale, "wp.claim.changed")}</p>
          <button type="button" onClick={onReload}>
            {tp(locale, "wp.common.reloadLatest")}
          </button>
        </div>
      );
    }
    case "invalid": {
      // The form says its own fields' errors; any other field, or none named, is said here, so a
      // refusal is never silent (security review of slice f, note 2).
      const isShownByForm =
        refusal.fields.length > 0 &&
        refusal.fields.every((item) => formFields.includes(item.field));
      if (isShownByForm) return null;
      // ST-064: a claim on a business in a closed category; no change to the claim cures it.
      if (refusal.fields.some((item) => item.code === CATEGORY_CLOSED)) {
        return (
          <div role="alert">
            <p>{tp(locale, "wp.category.closed")}</p>
            <SupportLink />
          </div>
        );
      }
      return <p role="alert">{t(locale, "err.GENERIC")}</p>;
    }
    case "signed-out":
      return (
        <div role="alert">
          <p>{tp(locale, "wp.common.signedOut")}</p>
          <SignInLink returnTo={pathname} />
        </div>
      );
    case "not-found":
      return <p role="alert">{tp(locale, "wp.common.noAccess")}</p>;
    case "rate-limited":
      return (
        <p role="alert">
          {refusal.retryAfterSeconds === null
            ? tp(locale, "wp.common.tryLater")
            : tp(locale, "wp.common.tryAgainIn", {
                time: waitText(refusal.retryAfterSeconds, locale),
              })}
        </p>
      );
    case "offline":
      return <p role="alert">{tp(locale, "wp.common.offline")}</p>;
    default:
      return <p role="alert">{t(locale, "err.NETWORK")}</p>;
  }
}
