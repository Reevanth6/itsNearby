"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { listClaims, type ClaimsOutcome, type ClaimSummary } from "@/lib/claims-api";
import { isProviderCopyKey, tp } from "@/lib/copy-provider";
import { t, type Locale } from "@/lib/i18n";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { useTabTitle } from "@/lib/use-page-title";
import { attentionOf, branchName, confirmLocationOf, recentlyEndedOf } from "./attention";
import { useBusinessBranches } from "./branch/useBusinessBranches";
import { canOpenBranch, catalogRightsOf } from "./catalog/catalog-access";
import { statusText } from "./claim/claim-text";
import { BRANCH_LOCATION_ID, branchPath, catalogPath, claimPath, verificationPath } from "./paths";
import { useProviderLocale } from "./ProviderLocale";
import { LoadingState, SupportLink } from "./ProviderParts";
import { ProviderRefusalNotice } from "./ProviderRefusalNotice";
import { businessName } from "./ProviderShell";
import { isSuspended } from "./suspension";
import {
  RentalCheckRows,
  RentalChecksSaid,
  useRentalChecks,
  type RentalChecks,
} from "./today/RentalChecks";
import {
  ShopReportRows,
  ShopReportsSaid,
  useShopReports,
  type ShopReports,
} from "./today/ShopReports";
import { TodayBranch } from "./today/TodayBranch";
import { useBusiness } from "./useProviderBusiness";
import { canStartVerification } from "./YourClaims";

// SCR-WP-01 (ST-053 slice b; design §12, §17.3, §20 U3/U4; AC-b3, AC-b4): the business's state,
// what needs attention, and the free-tier card, which is never hidden (ENT-01, UX-INV-09). No KPI
// tiles (PO §13 Q3). ST-097a: a branch's live status and products come first (SCR-MP-01).

type Claims = ClaimsOutcome<ClaimSummary[]> | null;

/** Sent, and waiting for our team. */
const IN_OUR_HANDS: ReadonlySet<string> = new Set(["SUBMITTED", "IN_REVIEW"]);
/** Where the claim says it better than its business, which is UNVERIFIED in all of them. */
const SAID_BY_CLAIM: ReadonlySet<string> = new Set([
  "DRAFT",
  "INFO_REQUESTED",
  "APPEALED",
  "REJECTED",
  "EXPIRED",
]);

export function Overview() {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const branches = useBusinessBranches(business.id, locale);
  const claims = useClaims(business.id);
  // Here, and not in the list that draws them: that one is drawn anew once the branches are read.
  const shop = useShopReports(business.id);
  // API-40.21 lists the newest first.
  const claim = claims?.status === "found" ? (claims.value[0] ?? null) : null;
  const [chosenId, setChosenId] = useState<string | null>(null);
  const verification = verificationLine(business.verificationStatus, claims, locale);
  const heading = tp(locale, "wp.shell.overview");
  useTabTitle(
    tp(locale, "wp.shell.pageTitle", { page: heading, business: businessName(business, locale) }),
  );
  // A suspended branch isn't a missing one (ST-081): nothing here is for its owner to add.
  // Until the branches are read, nothing is said to be missing.
  const list = branches.read?.status === "found" ? branches.read.value : null;
  const isShopMissing =
    business.verificationStatus === "VERIFIED" &&
    business.publishedBranchCount === 0 &&
    !isSuspended(business) &&
    list !== null &&
    !list.some((branch) => isSuspended(business, branch.status));
  const today = list?.filter((branch) => !isSuspended(business, branch.status)) ?? [];
  const shown = today.find((branch) => branch.id === chosenId) ?? today[0];
  const attentionProps = {
    shop,
    branches: branches.read,
    onRetry: branches.reload,
    canVerify: canStartVerification(business, claims?.status === "found" ? claims.value : null),
    appealable: claim?.appealable === true ? claim : null,
  };
  const attention =
    !isSuspended(business) &&
    (shown !== undefined && catalogRightsOf(business, shown.status).canWrite ? (
      <AttentionWithRentals {...attentionProps} branchId={shown.id} />
    ) : (
      <Attention {...attentionProps} />
    ));
  return (
    <>
      <h1>{heading}</h1>
      <OperationalBanner business={business} locale={locale} />
      {today.length > 1 && (
        <label className="branch-choice">
          {tp(locale, "wp.branches.choose")}
          <select value={shown.id} onChange={(event) => setChosenId(event.target.value)}>
            {today.map((branch) => (
              <option key={branch.id} value={branch.id}>
                {branchName(branch, locale)}
              </option>
            ))}
          </select>
        </label>
      )}
      <div className="overview-layout">
        <div>
          {shown === undefined ? (
            attention
          ) : (
            // A new tree for another branch: no status or row of one shows under the other's name.
            <TodayBranch key={shown.id} summary={shown}>
              {attention}
            </TodayBranch>
          )}
        </div>
        <div>
          <section aria-labelledby="verification">
            <h2 id="verification">{tp(locale, "wp.overview.verification.title")}</h2>
            {verification !== null && <p>{verification}</p>}
            {isShopMissing && (
              // DEC-059 item 3: no branch is published, so customers can't find it.
              <p>{tp(locale, "wp.claim.approvedUnpublished")}</p>
            )}
            {claim !== null && (
              <p>
                {/* BUG-045: nothing else tells the owner that our team wrote something. */}
                <Link href={claimPath(claim.id)}>
                  {tp(
                    locale,
                    claim.hasMessage ? "wp.claim.teamMessage" : "wp.overview.verification.seeClaim",
                  )}
                </Link>
              </p>
            )}
            {business.verificationStatus === "REVOKED" && <SupportLink />}
          </section>
          <section aria-labelledby="free-tier" className="free-tier">
            <h2 id="free-tier">{tp(locale, "wp.overview.free.title")}</h2>
            <p>{tp(locale, "wp.overview.free.body")}</p>
          </section>
        </div>
      </div>
    </>
  );
}

/**
 * Where the verification stands. The business stays UNVERIFIED while a claim is looked at and after
 * it is turned down, so its newest claim says it (BUG-026, BUG-033); until the claims are read,
 * nothing is said that may be wrong.
 */
function verificationLine(status: string, claims: Claims, locale: Locale): string | null {
  if (status === "UNVERIFIED") {
    if (claims === null) return null;
    if (claims.status !== "found") return tp(locale, "wp.home.claimsFailed");
    const newest = claims.value[0]?.status ?? "";
    if (IN_OUR_HANDS.has(newest)) return tp(locale, "wp.overview.verification.PENDING");
    if (SAID_BY_CLAIM.has(newest)) return statusText(newest, locale);
  }
  const key = `wp.overview.verification.${status}`;
  const shortKey = `${key}.short`;
  if (isProviderCopyKey(shortKey)) return tp(locale, shortKey);
  return isProviderCopyKey(key) ? tp(locale, key) : status;
}

/** A closed business says so first; the shell says that one is suspended, on every page. */
function OperationalBanner({ business, locale }: { business: ProviderBusiness; locale: Locale }) {
  switch (business.operationalStatus) {
    case "TEMPORARILY_CLOSED":
      return <p role="note">{t(locale, "profile.temporarilyClosed")}</p>;
    case "PERMANENTLY_CLOSED":
      return (
        <div role="note">
          <p>{tp(locale, "wp.profile.state.permanentReadOnly")}</p>
          <SupportLink />
        </div>
      );
    default:
      return null;
  }
}

type AttentionProps = {
  /** What customers say is wrong (ST-071). */
  shop: ShopReports;
  branches: ProviderOutcome<BranchSummary[]> | null;
  onRetry: () => void;
  /** The business waits for its owner to verify it, by an appeal or a new claim (BUG-024). */
  canVerify: boolean;
  /** Its newest claim, when it was turned down and can still be appealed (BUG-033). */
  appealable: ClaimSummary | null;
};

/** The shown branch's rentals to check come first (ST-111), for those who may answer. */
function AttentionWithRentals({ branchId, ...props }: AttentionProps & { branchId: string }) {
  return <Attention {...props} checks={useRentalChecks(branchId)} />;
}

function Attention(props: AttentionProps & { checks?: RentalChecks }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const pathname = usePathname();
  const { branches, checks, shop } = props;
  const heading = useRef<HTMLHeadingElement>(null);
  if (branches === null) return <LoadingState onRetry={props.onRetry} />;
  if (branches.status !== "found") {
    return <ProviderRefusalNotice refusal={branches} returnTo={pathname} onRetry={props.onRetry} />;
  }
  const now = new Date();
  // An appeal comes before a new claim, as it is over after 30 days.
  const verify =
    props.appealable !== null
      ? {
          key: "appeal",
          text: tp(locale, "wp.overview.attention.appeal"),
          href: claimPath(props.appealable.id),
        }
      : {
          key: "verify",
          text: tp(locale, "wp.overview.attention.verify"),
          href: verificationPath(business.id),
        };
  const branchRows = branches.value.flatMap((branch) =>
    attentionOf(branch, locale).map((text) => ({
      key: `${branch.id}:${text}`,
      text,
      href: canOpenBranch(business)
        ? branchPath(business.id, branch.id)
        : catalogPath(business.id, branch.id),
    })),
  );
  // Only for someone who may open the branch: its place is confirmed there.
  const locationRows = !canOpenBranch(business)
    ? []
    : branches.value.flatMap((branch) => {
        const text = confirmLocationOf(branch, locale);
        const href = `${branchPath(business.id, branch.id)}#${BRANCH_LOCATION_ID}`;
        return text === null ? [] : [{ key: `${branch.id}:location`, text, href }];
      });
  const rows = [...(props.canVerify ? [verify] : []), ...branchRows, ...locationRows];
  const count = shop.reports.length + rows.length + (checks?.rentals.length ?? 0);
  const branchNameOf = (branchId: string) => {
    const branch = branches.value.find(({ id }) => id === branchId);
    return branch === undefined ? "" : branchName(branch, locale);
  };
  const recent = branches.value.flatMap((branch) => {
    const text = recentlyEndedOf(branch, now, locale);
    return text === null ? [] : [{ key: branch.id, text }];
  });
  return (
    <section aria-labelledby="attention">
      <h2 id="attention" ref={heading} tabIndex={-1}>
        {tp(locale, "wp.overview.attention.title", { count })}
      </h2>
      <ShopReportsSaid shop={shop} />
      {checks !== undefined && <RentalChecksSaid checks={checks} />}
      {count === 0 ? (
        <p>{tp(locale, "wp.overview.attention.none")}</p>
      ) : (
        <ul>
          {/* What customers say is wrong comes first (DEC-093). */}
          <ShopReportRows
            shop={shop}
            branchNameOf={branchNameOf}
            onAnswered={() => heading.current?.focus()}
          />
          {checks !== undefined && (
            <RentalCheckRows checks={checks} onAnswered={() => heading.current?.focus()} />
          )}
          {rows.map((row) => (
            <li key={row.key}>
              <Link href={row.href}>{row.text}</Link>
            </li>
          ))}
        </ul>
      )}
      {recent.length > 0 && (
        <>
          <h3>{tp(locale, "wp.overview.attention.recent")}</h3>
          <ul>
            {recent.map((row) => (
              <li key={row.key}>{row.text}</li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}

/**
 * The person's claims on this business, newest first (§28.1: by `target.businessId`, since a claim
 * can be moved to another business); null until they are read.
 */
function useClaims(businessId: string): Claims {
  const [claims, setClaims] = useState<Claims>(null);
  useEffect(() => {
    setClaims(null);
    let isCurrent = true;
    void listClaims().then((read) => {
      if (!isCurrent) return;
      const isOnThis = (claim: ClaimSummary) => claim.target.businessId === businessId;
      setClaims(read.status === "found" ? { ...read, value: read.value.filter(isOnThis) } : read);
    });
    return () => {
      isCurrent = false;
    };
  }, [businessId]);
  return claims;
}
