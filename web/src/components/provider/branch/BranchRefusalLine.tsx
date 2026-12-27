"use client";

import { usePathname } from "next/navigation";
import { NOT_ALLOWED_CODE } from "@/lib/branch-hours-api";
import type { BranchRefusal } from "@/lib/branches-api";
import { tp } from "@/lib/copy-provider";
import { t } from "@/lib/i18n";
import { isConsentsFirst } from "@/lib/missing-consents";
import { useProviderLocale } from "../ProviderLocale";
import { SignInLink } from "../ProviderRefusalNotice";
import { locationRefusalLine } from "./branch-form";

// Why a branch save or look-up did nothing (ST-053 slice c1; design §12 common states, §33.3).
// What was typed stays in the form (§14); a field's problem is shown under the field instead.

export function BranchRefusalLine({
  refusal,
  onReload,
}: {
  refusal: BranchRefusal | null;
  onReload: () => void;
}) {
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  if (refusal === null) return null;
  if (isConsentsFirst(refusal)) return <p role="alert">{t(locale, "account.terms.tryAgain")}</p>;
  const line = locationRefusalLine(refusal, locale);
  if (line !== null) return <p role="alert">{line}</p>;
  switch (refusal.status) {
    case "invalid":
      // A 400 without errors[] names no field, so it is said here rather than dropped.
      return refusal.fields.length > 0 ? null : <p role="alert">{t(locale, "err.GENERIC")}</p>;
    case "conflict":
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
    case "not-found":
      return <p role="alert">{tp(locale, "wp.common.noAccess")}</p>;
    case "refused":
      if (refusal.code === NOT_ALLOWED_CODE)
        return (
          <div role="alert">
            <p>{tp(locale, "wp.suspended.now")}</p>
            <button type="button" onClick={onReload}>
              {tp(locale, "wp.common.reloadLatest")}
            </button>
          </div>
        );
      return <p role="alert">{t(locale, "err.GENERIC")}</p>;
    default:
      return <p role="alert">{t(locale, "err.NETWORK")}</p>;
  }
}
