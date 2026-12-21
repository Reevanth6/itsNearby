"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import {
  readBranch,
  SERVICE_AREA_ONLY,
  updateBranch,
  type BranchChanges,
  type BranchOutcome,
  type ProviderBranch,
} from "@/lib/branches-api";
import { tp } from "@/lib/copy-provider";
import type { BranchSummary } from "@/lib/provider-api";
import { branchName } from "../attention";
import { branchesPath, branchPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState, usePageTitle } from "../ProviderParts";
import { ProviderRefusalNotice } from "../ProviderRefusalNotice";
import { businessName, isKannadaName } from "../ProviderShell";
import { useBusiness } from "../useProviderBusiness";
import { hasPublicPoint } from "./branch-form";
import {
  LocationSection,
  NameSection,
  PrivateAddressSection,
  TypeSection,
  type SectionProps,
} from "./BranchSections";
import { useBranchWrites } from "./useBranchWrites";
import { useBusinessBranches } from "./useBusinessBranches";

// SCR-WP-06, a branch's details (ST-053 slice c1; design §12, §33.3, §33.10 item 4). The branch is
// read for its person and id, and a late answer dropped (architect m6, S-56). A branch of another
// business than the route's is not found (S-57): API-40.7 takes no business id.

export function BranchPage({ branchId }: { branchId: string }) {
  const { business } = useBusiness();
  const pathname = usePathname();
  const branch = useBranchRead(branchId);
  if (branch.read === null) return <LoadingState onRetry={branch.reload} />;
  const read = branch.read;
  if (read.status !== "found" || read.value.businessId !== business.id) {
    const refusal = read.status === "found" ? { status: "not-found" as const } : read;
    return <ProviderRefusalNotice refusal={refusal} returnTo={pathname} onRetry={branch.reload} />;
  }
  // A new tree for another branch: nothing typed or fixed for one is kept for the next (m6).
  return <BranchDetails key={read.value.id} {...branch} branch={read.value} />;
}

type BranchRead = ReturnType<typeof useBranchRead>;

function BranchDetails(props: Omit<BranchRead, "read"> & { branch: ProviderBranch }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const { branch } = props;
  const writes = useBranchWrites();
  // The latest version, so a section saved after another never sends a stale one (m1).
  const version = useRef(branch.version);
  useEffect(() => {
    version.current = branch.version;
  }, [branch.version]);
  const name = branchName(branch, locale);
  usePageTitle(
    tp(locale, "wp.branch.pageTitle", { branch: name, business: businessName(business, locale) }),
  );
  const sectionProps: SectionProps = {
    branch,
    writes,
    reloads: props.reloads,
    update: (changes: BranchChanges, guard: CallGuard) =>
      updateBranch({ id: branch.id, version: version.current }, changes, guard),
    // The answer's version reaches the ref in the effect above, before the next tap.
    onSaved: props.replace,
    onReload: props.reload,
  };
  return (
    <>
      <BranchSwitcher branch={branch} />
      <h1 lang={isKannadaName(branch.nameKn, locale) ? "kn" : undefined}>{name}</h1>
      <NameSection {...sectionProps} />
      <TypeSection branch={branch} />
      {hasPublicPoint(branch.locationType) && <LocationSection {...sectionProps} />}
      {branch.locationType === SERVICE_AREA_ONLY && <PrivateAddressSection {...sectionProps} />}
    </>
  );
}

/**
 * API-40.7 for this person and branch. A reload keeps the page (and what was typed) until the
 * answer comes; another person or branch starts again, and an answer for the last one is dropped.
 */
function useBranchRead(branchId: string) {
  const { session } = useProviderLocale();
  const userId = session.user?.id ?? null;
  const key = `${userId}:${branchId}`;
  const [read, setRead] = useState<{ key: string; outcome: BranchOutcome<ProviderBranch> }>();
  const [reloads, setReloads] = useState(0);
  useEffect(() => {
    // Signed out: the shell shows the sign-in, and nothing is read for the last person.
    if (userId === null) return;
    const controller = new AbortController();
    const guard = { signal: controller.signal, userId };
    void readBranch(branchId, guard).then((outcome) => {
      if (!controller.signal.aborted) setRead({ key, outcome });
    });
    return () => controller.abort();
  }, [branchId, userId, key, reloads]);
  return {
    read: read?.key === key ? read.outcome : null,
    reloads,
    reload: () => setReloads((count) => count + 1),
    replace: (next: ProviderBranch) => setRead({ key, outcome: { status: "found", value: next } }),
  };
}

/**
 * The caller's other branches of this business (API-40.6b), to move between; it moves only on
 * "Open" (WCAG 3.2.2, as the business switcher). Without the list the page still works.
 */
function BranchSwitcher({ branch }: { branch: ProviderBranch }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const router = useRouter();
  const branches = useBusinessBranches(business.id, locale).read;
  const [chosen, setChosen] = useState(branch.id);
  const items: BranchSummary[] = branches?.status === "found" ? branches.value : [];
  return (
    <nav aria-label={tp(locale, "wp.branches.title")}>
      <p>
        <Link href={branchesPath(business.id)}>{tp(locale, "wp.branches.all")}</Link>
      </p>
      {items.length > 1 && (
        <form
          onSubmit={(event) => {
            event.preventDefault();
            if (chosen !== branch.id) router.push(branchPath(business.id, chosen));
          }}
        >
          <label>
            {tp(locale, "wp.branches.choose")}{" "}
            <select value={chosen} onChange={(event) => setChosen(event.target.value)}>
              {items.map((item) => (
                <option
                  key={item.id}
                  value={item.id}
                  lang={isKannadaName(item.nameKn, locale) ? "kn" : undefined}
                >
                  {branchName(item, locale)}
                </option>
              ))}
            </select>
          </label>{" "}
          <button type="submit">{tp(locale, "wp.shell.switchGo")}</button>
        </form>
      )}
    </nav>
  );
}
