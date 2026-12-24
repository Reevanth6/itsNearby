"use client";

import Link from "next/link";
import type { ClaimsOutcome, ClaimSummary } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import type { MyBusiness } from "@/lib/provider-api";
import { OPEN_STATUSES, statusText } from "./claim/claim-text";
import { namedLine } from "./named-line";
import { claimPath } from "./paths";
import { useProviderLocale } from "./ProviderLocale";

// Home's "Your claims" (ST-053 slice f; design §27.2, §28.1, §28.3 U45, §30.1 item 8): the open
// claims, INFO_REQUESTED first because it waits on the person, then rejected ones while they can
// still be appealed (UX U61, §33.1). Newest first within each.

/** The claims home lists, in its order. */
export function listedClaims(claims: readonly ClaimSummary[]): ClaimSummary[] {
  const rank = (claim: ClaimSummary) =>
    claim.status === "INFO_REQUESTED" ? 0 : OPEN_STATUSES.has(claim.status) ? 1 : 2;
  return claims
    .filter(
      (claim) =>
        OPEN_STATUSES.has(claim.status) || (claim.status === "REJECTED" && claim.appealable),
    )
    .sort(
      (first, second) =>
        rank(first) - rank(second) || second.createdAt.localeCompare(first.createdAt),
    );
}

/** Whether any claim is open: then home never jumps to the one business (§30 item 5). */
export function hasOpenClaim(claims: readonly ClaimSummary[]): boolean {
  return claims.some((claim) => OPEN_STATUSES.has(claim.status));
}

/**
 * Whether the person can start verifying a business: a draft they made, with no open claim on it.
 * Never while the claims are unread (`null`), as they may hide an open one.
 */
export function canStartVerification(
  business: Pick<MyBusiness, "id" | "roles" | "verificationStatus">,
  claims: readonly ClaimSummary[] | null,
): boolean {
  return (
    claims !== null &&
    business.roles.includes("DRAFT_CREATOR") &&
    business.verificationStatus === "UNVERIFIED" &&
    !hasOpenClaim(claims.filter((claim) => claim.target.businessId === business.id))
  );
}

type Props = { read: ClaimsOutcome<ClaimSummary[]>; onRetry: () => void };

export function YourClaims({ read, onRetry }: Props) {
  const { locale } = useProviderLocale();
  if (read.status !== "found") {
    return (
      <section aria-labelledby="your-claims">
        <h2 id="your-claims">{tp(locale, "wp.home.claims")}</h2>
        <div role="alert">
          <p>{tp(locale, "wp.home.claimsFailed")}</p>
          <button type="button" onClick={onRetry}>
            {tp(locale, "wp.common.retry")}
          </button>
        </div>
      </section>
    );
  }
  const claims = listedClaims(read.value);
  if (claims.length === 0) return null;
  return (
    <section aria-labelledby="your-claims">
      <h2 id="your-claims">{tp(locale, "wp.home.claims")}</h2>
      <ul>
        {claims.map((claim) => (
          <li key={claim.id}>
            <Link href={claimPath(claim.id)}>
              {namedLine(locale, "wp.home.claimLine", claim.target.name, {
                status: statusText(claim.status, locale),
              })}
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}
