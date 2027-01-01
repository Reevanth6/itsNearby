"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import { profilePath } from "@/lib/branch-path";
import {
  PUBLISHED,
  readBranch,
  SERVICE_AREA_ONLY,
  STOREFRONT,
  updateBranch,
  type BranchChanges,
  type BranchOutcome,
  type ProviderBranch,
} from "@/lib/branches-api";
import { tpAs } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { BranchSummary } from "@/lib/provider-api";
import { useTabTitle } from "@/lib/use-page-title";
import { branchName } from "../attention";
import { useBusinessWords } from "../business-words";
import { canOpenBranch } from "../catalog/catalog-access";
import { branchesPath, branchHoursPath, branchPath, branchStatusPath, catalogPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState } from "../ProviderParts";
import { ProviderRefusalNotice } from "../ProviderRefusalNotice";
import { businessName, isKannadaName } from "../ProviderShell";
import { StandeeCard } from "../standee/StandeeCard";
import { isSuspended, ReadOnlyWhile, SuspendedBranchNotice } from "../suspension";
import { useBusiness } from "../useProviderBusiness";
import { hasPublicPoint } from "./branch-form";
import { ManageSection, PublishSection } from "./BranchPublication";
import {
  LocationSection,
  NameSection,
  PrivateAddressSection,
  TypeSection,
  type SectionProps,
} from "./BranchSections";
import { ContactsSection } from "./ContactsSection";
import { PreviewSection } from "./PreviewSection";
import { ServiceAreaSection } from "./ServiceAreaSection";
import { useBranchWrites } from "./useBranchWrites";
import { useBusinessBranches } from "./useBusinessBranches";

// SCR-WP-06, a branch's details (ST-053 slices c1, c2; design §12, §33.3, §33.10 items 4, 6–8).
// The branch is read for its person and id, and a late answer dropped (architect m6, S-56). A
// branch of another business than the route's is not found (S-57): API-40.7 takes no business id.
// API-40.6b is read again for each new version, so the checklist follows every save (m2).

export function BranchPage({ branchId }: { branchId: string }) {
  const { business } = useBusiness();
  // S-86: a person with only the catalog never asks API-40.7 for a page it would refuse.
  if (!canOpenBranch(business)) return <CatalogInstead branchId={branchId} />;
  return <BranchReadPage branchId={branchId} />;
}

function BranchReadPage({ branchId }: { branchId: string }) {
  const { business } = useBusiness();
  const pathname = usePathname();
  const branch = useBranchRead(branchId);
  if (branch.read === null) return <LoadingState onRetry={branch.reload} />;
  const read = branch.read;
  if (read.status !== "found" || read.value.businessId !== business.id) {
    const refusal = read.status === "found" ? { status: "not-found" as const } : read;
    const notice = (
      <ProviderRefusalNotice refusal={refusal} returnTo={pathname} onRetry={branch.reload} />
    );
    if (refusal.status !== "not-found") return notice;
    return <CatalogInstead branchId={branchId} notice={notice} />;
  }
  // A new tree for another branch: nothing typed or fixed for one is kept for the next (m6).
  return <BranchDetails key={read.value.id} {...branch} branch={read.value} />;
}

/**
 * A branch the caller can't open but 40.6b lists: a catalog editor's (slice e1, the architect's
 * answer to §38.7 Q3). It says what the person can do there instead of "not found" (UX review
 * 21). After a 404, `notice` shows until the list is read; with no branch role, loading does.
 */
function CatalogInstead({ branchId, notice }: { branchId: string; notice?: React.ReactNode }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const { kind } = useBusinessWords();
  const pathname = usePathname();
  const branches = useBusinessBranches(business.id, locale);
  const read = branches.read;
  if (read === null) return notice ?? <LoadingState onRetry={branches.reload} />;
  const isListed = read.status === "found" && read.value.some((item) => item.id === branchId);
  if (!isListed)
    return (
      notice ?? (
        <ProviderRefusalNotice
          refusal={read.status === "found" ? { status: "not-found" } : read}
          returnTo={pathname}
          onRetry={branches.reload}
        />
      )
    );
  return (
    <>
      <p>{tpAs(locale, kind, "wp.catalog.catalogOnly")}</p>
      <p>
        <Link href={catalogPath(business.id, branchId)}>
          {tpAs(locale, kind, "wp.catalog.manage")}
        </Link>
      </p>
    </>
  );
}

type BranchRead = ReturnType<typeof useBranchRead>;

function BranchDetails(props: Omit<BranchRead, "read"> & { branch: ProviderBranch }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const { kind } = useBusinessWords();
  const { branch } = props;
  const writes = useBranchWrites();
  const branches = useBusinessBranches(business.id, locale, branch.version);
  const list = branches.read?.status === "found" ? branches.read.value : null;
  const summary = list?.find((item) => item.id === branch.id) ?? null;
  // The latest version, so a section saved after another never sends a stale one (m1).
  const version = useRef(branch.version);
  useEffect(() => {
    version.current = branch.version;
  }, [branch.version]);
  const name = branchName(branch, locale);
  useTabTitle(
    tp(locale, "wp.branch.pageTitle", { branch: name, business: businessName(business, locale) }),
  );
  const sectionProps: SectionProps = {
    branch,
    writes,
    reloads: props.reloads,
    update: (changes: BranchChanges, guard: CallGuard) =>
      updateBranch({ id: branch.id, version: version.current }, changes, guard),
    current: () => ({ id: branch.id, version: version.current }),
    // The answer's version reaches the ref in the effect above, before the next tap.
    onSaved: props.replace,
    amend: props.amend,
    onReload: props.reload,
  };
  // J04: a suspended branch, or a branch of a suspended business, is read and not changed.
  const isPaused = isSuspended(business, branch.status);
  return (
    <>
      <BranchSwitcher branch={branch} items={list ?? []} />
      <h1 lang={isKannadaName(branch.nameKn, locale) ? "kn" : undefined}>{name}</h1>
      <nav aria-label={tp(locale, "wp.branch.moreLabel")}>
        <Link href={branchHoursPath(branch.businessId, branch.id)}>
          {tp(locale, "wp.branch.hoursLink")}
        </Link>
        {" · "}
        <Link href={branchStatusPath(branch.businessId, branch.id)}>
          {tp(locale, "wp.branch.statusLink")}
        </Link>
        {" · "}
        <Link href={catalogPath(branch.businessId, branch.id)}>
          {tpAs(locale, kind, "wp.catalog.title")}
        </Link>
      </nav>
      {branch.status === PUBLISHED && !isPaused && (
        // Only while customers can open it: a link to a page that isn't there is a broken promise
        // (design §12 q11). A tab of its own keeps what is typed here.
        <p>
          <Link href={profilePath(locale, branch.id)} target="_blank" rel="noopener noreferrer">
            {tp(locale, "wp.branch.viewPublic")}
          </Link>
        </p>
      )}
      <SuspendedBranchNotice business={business} branchStatus={branch.status} />
      <ReadOnlyWhile isPaused={isPaused}>
        <NameSection {...sectionProps} />
        <TypeSection branch={branch} />
        {hasPublicPoint(branch.locationType) && <LocationSection {...sectionProps} />}
        {branch.locationType === SERVICE_AREA_ONLY && <PrivateAddressSection {...sectionProps} />}
        {branch.locationType !== STOREFRONT && <ServiceAreaSection {...sectionProps} />}
        <ContactsSection {...sectionProps} />
      </ReadOnlyWhile>
      {!isPaused && <PublishSection {...sectionProps} summary={summary} />}
      <PreviewSection branch={branch} person={props.person} onReload={props.reload} />
      <StandeeCard branch={branch} />
      {!isPaused && <ManageSection {...sectionProps} />}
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
  const [read, setRead] = useState<ReadState>();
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
    /** Whom the branch was read for: the details show only a read, so never "" there. */
    person: userId ?? "",
    reloads,
    reload: () => setReloads((count) => count + 1),
    replace: (next: ProviderBranch) => setRead({ key, outcome: { status: "found", value: next } }),
    // A save that answers part of the branch (c2's areas, contacts) changes only that part.
    amend: (changes: Partial<ProviderBranch>) => setRead((last) => amended(last, key, changes)),
  };
}

type ReadState = { key: string; outcome: BranchOutcome<ProviderBranch> };

/**
 * The last read with part of the branch changed. Only a mounted details tree saves (a late answer
 * is dropped), on this key's branch, so the last read is that branch's; anything else is left as
 * it is, never half built.
 */
export function amended(
  last: ReadState | undefined,
  key: string,
  changes: Partial<ProviderBranch>,
): ReadState | undefined {
  if (last?.key !== key || last.outcome.status !== "found") return last;
  return { key, outcome: { status: "found", value: { ...last.outcome.value, ...changes } } };
}

/**
 * The caller's other branches of this business (API-40.6b), to move between; it moves only on
 * "Open" (WCAG 3.2.2, as the business switcher). Without the list the page still works.
 */
function BranchSwitcher({ branch, items }: { branch: ProviderBranch; items: BranchSummary[] }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const router = useRouter();
  const [chosen, setChosen] = useState(branch.id);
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
