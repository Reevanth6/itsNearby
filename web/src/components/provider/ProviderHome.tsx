"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { listClaims, type ClaimsOutcome, type ClaimSummary } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import { readMyBusinesses, type MyBusiness, type ProviderOutcome } from "@/lib/provider-api";
import { ONBOARDING_PATH, verificationPath } from "./paths";
import { useProviderLocale } from "./ProviderLocale";
import { LoadingState, PlainHeader, usePageTitle } from "./ProviderParts";
import { DASHBOARD_PATH, ProviderRefusalNotice, SignInLink } from "./ProviderRefusalNotice";
import { businessPath, isKannadaName, listedName } from "./ProviderShell";
import { hasOpenClaim, YourClaims } from "./YourClaims";

// `/provider` (ST-053 slices b and f; design §17.3, §27.2, §30 item 5, §30.1 item 8; AC-b1, AC-b2):
// the person's claims and businesses, read together. One business and no open claim goes straight
// to it; otherwise "Your claims" comes first, then the businesses, and the way to create or claim
// one. The chosen id goes only in the URL, never in storage.

type Reads = { businesses: ProviderOutcome<MyBusiness[]>; claims: ClaimsOutcome<ClaimSummary[]> };

export function ProviderHome() {
  const { session } = useProviderLocale();
  const userId = session.user?.id ?? null;
  const [reads, setReads] = useState<Reads | null>(null);
  const [reloads, setReloads] = useState(0);
  const router = useRouter();

  useEffect(() => {
    setReads(null);
    if (userId === null) return;
    let isCurrent = true;
    void Promise.all([readMyBusinesses(), listClaims()]).then(([businesses, claims]) => {
      if (!isCurrent) return;
      const isOnlyOne = businesses.status === "found" && businesses.value.length === 1;
      if (isOnlyOne && claims.status === "found" && !hasOpenClaim(claims.value)) {
        router.replace(businessPath(businesses.value[0].id));
        return;
      }
      setReads({ businesses, claims });
    });
    return () => {
      isCurrent = false;
    };
  }, [userId, reloads, router]);

  const reload = () => setReloads((count) => count + 1);
  return (
    <>
      <PlainHeader />
      <main className="provider">
        <HomeBody reads={userId === null ? "signed-out" : reads} onRetry={reload} />
      </main>
    </>
  );
}

function HomeBody(props: { reads: Reads | "signed-out" | null; onRetry: () => void }) {
  const { reads } = props;
  if (reads === "signed-out") return <SignInLink returnTo={DASHBOARD_PATH} />;
  if (reads === null) return <LoadingState onRetry={props.onRetry} />;
  if (reads.businesses.status !== "found") {
    return (
      <ProviderRefusalNotice
        refusal={reads.businesses}
        returnTo={DASHBOARD_PATH}
        onRetry={props.onRetry}
      />
    );
  }
  const businesses = reads.businesses.value;
  // Unread claims may hide an open one, so then no business offers "Start verification".
  const claims = reads.claims.status === "found" ? reads.claims.value : null;
  return (
    <>
      <Heading hasBusinesses={businesses.length > 0} />
      <YourClaims read={reads.claims} onRetry={props.onRetry} />
      {businesses.length > 0 && <Businesses businesses={businesses} claims={claims} />}
    </>
  );
}

function Heading({ hasBusinesses }: { hasBusinesses: boolean }) {
  const { locale } = useProviderLocale();
  const heading = tp(locale, hasBusinesses ? "wp.shell.chooseBusiness" : "wp.overview.noBusiness");
  usePageTitle(tp(locale, "wp.shell.pageTitleHome", { page: heading }));
  return (
    <>
      <h1>{heading}</h1>
      {!hasBusinesses && <p>{tp(locale, "wp.overview.noBusinessBody")}</p>}
      <p>
        <Link href={ONBOARDING_PATH}>
          {tp(locale, hasBusinesses ? "wp.home.addAnother" : "wp.overview.noBusiness")}
        </Link>
      </p>
    </>
  );
}

/**
 * The businesses, each a link; a draft the person created with no open claim offers "Start
 * verification" (architect §28.1 minor), which goes to step 3 for it.
 */
function Businesses(props: { businesses: MyBusiness[]; claims: ClaimSummary[] | null }) {
  const { businesses, claims } = props;
  const { locale } = useProviderLocale();
  const claimed = new Set(
    (claims ?? []).filter((claim) => hasOpenClaim([claim])).map((claim) => claim.target.businessId),
  );
  return (
    <section aria-labelledby="your-businesses">
      <h2 id="your-businesses">{tp(locale, "wp.home.businesses")}</h2>
      <ul>
        {businesses.map((business) => {
          const name = listedName(business, locale);
          const canStart =
            claims !== null &&
            business.roles.includes("DRAFT_CREATOR") &&
            business.verificationStatus === "UNVERIFIED" &&
            !claimed.has(business.id);
          return (
            <li key={business.id}>
              <Link
                href={businessPath(business.id)}
                lang={isKannadaName(business.nameKn, locale) ? "kn" : undefined}
              >
                {name}
              </Link>
              {canStart && (
                <>
                  {" "}
                  <Link
                    href={verificationPath(business.id)}
                    aria-label={tp(locale, "wp.home.startLabel", { business: name })}
                  >
                    {tp(locale, "wp.home.startVerification")}
                  </Link>
                </>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
