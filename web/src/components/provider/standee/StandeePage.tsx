"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useState } from "react";
import { addressSpeakerOf, tpAs, type Speaker } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { BranchSummary } from "@/lib/provider-api";
import { canMakeStandee, standeeAddress } from "@/lib/standee";
import { useTabTitle } from "@/lib/use-page-title";
import { branchName } from "../attention";
import { useBusinessBranches } from "../branch/useBusinessBranches";
import { branchPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState } from "../ProviderParts";
import { ProviderRefusalNotice } from "../ProviderRefusalNotice";
import { businessName, isKannadaName } from "../ProviderShell";
import { useBusiness } from "../useProviderBusiness";
import { StandeeDrawing, standeeLabel } from "./StandeeDrawing";
import { useStandeeSite } from "./StandeeSite";
import { useStandeeLine } from "./useStandeeLine";
import "./standee.css";

// ST-098 (DEC-083): a branch's QR standee, seen here as it prints. It holds only what customers
// already see: the business's name, its verified label and its branch's address on this site.

const SIZES = ["A5", "A4"] as const;

export function StandeePage({ branchId }: { branchId: string }) {
  const site = useStandeeSite();
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const pathname = usePathname();
  const branches = useBusinessBranches(business.id, locale);
  const read = branches.read;
  if (site !== null && read === null) return <LoadingState onRetry={branches.reload} />;
  const branch =
    read?.status === "found" ? read.value.find((item) => item.id === branchId) : undefined;
  // Switched off, there is no such page; nor is there for a branch of another business (S-57).
  if (site === null || branch === undefined) {
    const isRefused = site !== null && read !== null && read.status !== "found";
    return (
      <ProviderRefusalNotice
        refusal={isRefused ? read : { status: "not-found" }}
        returnTo={pathname}
        onRetry={branches.reload}
      />
    );
  }
  return <Standee site={site} branch={branch} />;
}

function Standee({ site, branch }: { site: string; branch: BranchSummary }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const name = branchName(branch, locale);
  useTabTitle(
    tp(locale, "wp.standee.pageTitle", { branch: name, business: businessName(business, locale) }),
  );
  return (
    <>
      <p>
        <Link href={branchPath(business.id, branch.id)}>
          {tp(locale, "wp.hours.back", { branch: name })}
        </Link>
      </p>
      <h1>
        {tp(locale, "wp.standee.title")}:{" "}
        <span lang={isKannadaName(branch.nameKn, locale) ? "kn" : undefined}>{name}</span>
      </h1>
      {canMakeStandee(business, branch.status) ? (
        <Sheet address={standeeAddress(site, branch.id)} speaker={addressSpeakerOf(branch)} />
      ) : (
        <p>{tp(locale, "wp.standee.notYet")}</p>
      )}
    </>
  );
}

/** `speaker`: a branch that shows only its area has no counter or wall to put it on (DEC-112). */
function Sheet({ address, speaker }: { address: string; speaker: Speaker }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const pathname = usePathname();
  const [size, setSize] = useState<(typeof SIZES)[number]>("A5");
  const line = useStandeeLine(business.categoryIds);
  if (line.read === null) return <LoadingState onRetry={line.reload} />;
  if (line.read.status !== "found")
    return <ProviderRefusalNotice refusal={line.read} returnTo={pathname} onRetry={line.reload} />;
  return (
    <>
      {/* The paper for the browser's print dialog; no margin, so the colours reach the edge. */}
      <style>{`@page{size:${size};margin:0}`}</style>
      <section aria-label={tp(locale, "wp.standee.size")}>
        <fieldset className="standee-sizes">
          <legend>{tp(locale, "wp.standee.size")}</legend>
          {SIZES.map((option) => (
            <label key={option}>
              <input
                type="radio"
                name="standee-size"
                checked={option === size}
                onChange={() => setSize(option)}
              />
              {tpAs(locale, speaker, `wp.standee.size.${option}`)}
            </label>
          ))}
        </fieldset>
        <button type="button" className="primary" onClick={() => window.print()}>
          {tp(locale, "wp.standee.print")}
        </button>
        <p>{tp(locale, "wp.standee.printHint")}</p>
      </section>
      <div className={`standee-sheet standee-${size}`}>
        <StandeeDrawing
          name={business.displayName}
          line={line.read.value}
          address={address}
          label={standeeLabel(locale, business.displayName, line.read.value)}
        />
      </div>
      <p>{tp(locale, "wp.standee.nameHint")}</p>
    </>
  );
}
