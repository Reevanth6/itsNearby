"use client";

import Link from "next/link";
import type { BranchRefusal } from "@/lib/branches-api";
import { tp } from "@/lib/copy-provider";
import type { ProviderRefusal } from "@/lib/provider-api";
import { signInHref } from "@/lib/returnTo";
import { useProviderLocale } from "./ProviderLocale";

// What a provider read's refusal means and what to do next (design §12, common states): one
// message for 403 and 404 with a way back; a sign-in that returns here; a retry for the rest.

export const DASHBOARD_PATH = "/provider";

type Props = { refusal: ProviderRefusal | BranchRefusal; returnTo: string; onRetry: () => void };

export function ProviderRefusalNotice({ refusal, returnTo, onRetry }: Props) {
  const { locale } = useProviderLocale();
  switch (refusal.status) {
    case "signed-out":
      return <SignInLink returnTo={returnTo} />;
    case "not-found":
      return (
        <div role="alert">
          <p>{tp(locale, "wp.common.noAccess")}</p>
          <p>
            <Link href={DASHBOARD_PATH}>{tp(locale, "wp.common.backToDashboard")}</Link>
          </p>
        </div>
      );
    default:
      return (
        <div role="alert">
          <p>{tp(locale, "wp.common.loadFailed")}</p>
          <button type="button" onClick={onRetry}>
            {tp(locale, "wp.common.retry")}
          </button>
        </div>
      );
  }
}

/** The sign-in gate: a link that brings the person back to this page (design §12). */
export function SignInLink({ returnTo }: { returnTo: string }) {
  const { locale } = useProviderLocale();
  return (
    <p>
      <Link href={signInHref(locale, returnTo)}>{tp(locale, "wp.common.signIn")}</Link>
    </p>
  );
}
