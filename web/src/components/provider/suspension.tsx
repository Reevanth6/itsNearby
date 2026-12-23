"use client";

import type { ReactNode } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { ProviderBusiness } from "@/lib/provider-api";
import { useProviderLocale } from "./ProviderLocale";
import { SupportLink } from "./ProviderParts";

// A suspended business's or branch's pages can be read and not changed (ST-081 slice 3; design
// §4.1, §7; J04). The API refuses every write; these only keep the person from typing for nothing.

const SUSPENDED = "SUSPENDED";

/** Staff suspended the business, or this branch of it. */
export function isSuspended(
  business: Pick<ProviderBusiness, "operationalStatus">,
  branchStatus?: string,
): boolean {
  return business.operationalStatus === SUSPENDED || branchStatus === SUSPENDED;
}

/**
 * For the whole business, on every page of it (the shell). A suspended branch of an open business
 * says so on its own pages.
 */
export function SuspendedNotice({ text }: { text: ProviderCopyKey }) {
  const { locale } = useProviderLocale();
  return (
    <div role="note" className="notice">
      <p>{tp(locale, text)}</p>
      <SupportLink />
    </div>
  );
}

export function SuspendedBranchNotice({
  business,
  branchStatus,
}: {
  business: ProviderBusiness;
  branchStatus: string;
}) {
  if (isSuspended(business) || branchStatus !== SUSPENDED) return null;
  return <SuspendedNotice text="wp.suspended.branch" />;
}

/**
 * Forms that show what is saved but take nothing: the browser disables every field and button in
 * it, also ones added later (HTML's `fieldset disabled`).
 */
export function ReadOnlyWhile({ isPaused, children }: { isPaused: boolean; children: ReactNode }) {
  // Always the same element, so a suspension that arrives while someone types keeps their words.
  return (
    <fieldset role="presentation" disabled={isPaused} className="read-only">
      {children}
    </fieldset>
  );
}
