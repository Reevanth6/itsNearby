"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { CREATE_BRANCH_PERMISSION } from "@/lib/branches-api";
import { tpAs, type Speaker } from "@/lib/business-kind";
import { isProviderCopyKey, tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { t, type Locale } from "@/lib/i18n";
import type { BranchSummary } from "@/lib/provider-api";
import { useTabTitle } from "@/lib/use-page-title";
import { branchName } from "../attention";
import { useBusinessWords } from "../business-words";
import { canOpenBranch } from "../catalog/catalog-access";
import { branchPath, catalogPath, newBranchPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState } from "../ProviderParts";
import { ProviderRefusalNotice } from "../ProviderRefusalNotice";
import { businessName, isKannadaName } from "../ProviderShell";
import { isSuspended } from "../suspension";
import { useBusiness } from "../useProviderBusiness";
import { useBusinessBranches } from "./useBusinessBranches";

// SCR-WP-05, the business's branches (ST-053 slice c1; design §12, §33.2; AC-c1): the caller's
// visible branches (an owner all, a branch manager their own), each with its status, type,
// locality (never an address, LOC-05), publish verdict and live status. "Add branch" shows by
// `permissions` (S-57, m4); the API decides either way. A table that reads as cards under 600 px.

const COLUMNS = ["name", "status", "type", "locality", "ready", "live"] as const;

export function BranchList() {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const pathname = usePathname();
  const branches = useBusinessBranches(business.id, locale);
  const heading = tp(locale, "wp.branches.title");
  useTabTitle(
    tp(locale, "wp.shell.pageTitle", { page: heading, business: businessName(business, locale) }),
  );
  const canAdd = business.permissions.includes(CREATE_BRANCH_PERMISSION) && !isSuspended(business);
  const read = branches.read;
  return (
    <>
      <h1>{heading}</h1>
      {canAdd && (
        <p>
          <Link href={newBranchPath(business.id)}>{tp(locale, "wp.branches.add")}</Link>
        </p>
      )}
      {read === null && <LoadingState onRetry={branches.reload} />}
      {read !== null && read.status !== "found" && (
        <ProviderRefusalNotice refusal={read} returnTo={pathname} onRetry={branches.reload} />
      )}
      {read?.status === "found" && read.value.length === 0 && (
        <p>{tp(locale, canAdd ? "wp.branches.empty" : "wp.branches.emptyManager")}</p>
      )}
      {read?.status === "found" && read.value.length > 0 && <BranchTable branches={read.value} />}
    </>
  );
}

function BranchTable({ branches }: { branches: BranchSummary[] }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  // DEC-112: a place to stay reads what customers see of each branch's address.
  const speaker = useBusinessWords().isStay ? "stay" : "general";
  const label = (column: (typeof COLUMNS)[number]) =>
    tpAs(locale, speaker, `wp.branches.column.${column}` as ProviderCopyKey);
  const canSeeBranch = canOpenBranch(business);
  const pathOf = canSeeBranch ? branchPath : catalogPath;
  // Explicit roles: the narrow screens' CSS shows rows as cards, which drops a table's own.
  return (
    <table className="branch-table" role="table">
      <thead role="rowgroup">
        <tr role="row">
          {COLUMNS.map((column) => (
            <th key={column} role="columnheader" scope="col">
              {label(column)}
            </th>
          ))}
        </tr>
      </thead>
      <tbody role="rowgroup">
        {branches.map((branch) => (
          <tr key={branch.id} role="row">
            <td role="cell" data-label={label("name")}>
              <Link
                href={pathOf(business.id, branch.id)}
                lang={isKannadaName(branch.nameKn, locale) ? "kn" : undefined}
              >
                {branchName(branch, locale)}
              </Link>
            </td>
            <td role="cell" data-label={label("status")}>
              {codeText(`wp.branches.status.${branch.status}`, branch.status, locale)}
            </td>
            <td role="cell" data-label={label("type")}>
              {codeText(
                `wp.branch.type.${branch.locationType}`,
                branch.locationType,
                locale,
                speaker,
              )}
            </td>
            <td role="cell" data-label={label("locality")}>
              {branch.localityName ?? tp(locale, "wp.branches.noLocality")}
            </td>
            <td role="cell" data-label={label("ready")}>
              {tp(
                locale,
                branch.publishBlockers.length === 0 ? "wp.branches.ready" : "wp.branches.notReady",
              )}
            </td>
            <td role="cell" data-label={label("live")}>
              {liveText(branch, locale)}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

/** A code's words; one this page doesn't know is shown as sent, never dropped. */
function codeText(key: string, code: string, locale: Locale, speaker: Speaker = "general"): string {
  return isProviderCopyKey(key) ? tpAs(locale, speaker, key) : code;
}

/** The live status while it is current; an ended one is "Not recently confirmed" (INV-06). */
function liveText(branch: BranchSummary, locale: Locale): string {
  const live = branch.liveStatus;
  if (live === null) return tp(locale, "wp.branches.liveNone");
  if (!live.isCurrent) return t(locale, "trust.notRecentlyConfirmed");
  return codeText(`wp.status.${live.status}`, live.status, locale);
}
