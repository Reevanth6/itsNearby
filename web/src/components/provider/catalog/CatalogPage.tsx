"use client";

import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { tpAs } from "@/lib/business-kind";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { NO_FILTER, type OfferFilter, type ProviderOffer } from "@/lib/offers-api";
import type { BranchSummary } from "@/lib/provider-api";
import { useTabTitle } from "@/lib/use-page-title";
import { canOpenBranch, catalogRightsOf, unmanagedNoticeOf } from "./catalog-access";
import { filterOf, hasFilter, queryOfFilter } from "./catalog-filter";
import { isolated, offerNameOf } from "./catalog-text";
import { AddLink, SavedLine } from "./CatalogAdd";
import { CatalogFilters } from "./CatalogFilters";
import { OfferRow } from "./OfferRow";
import { SaidWords, Titled, type Said } from "./Titled";
import { offerKindOf, useCategoryNames } from "./useCategoryNames";
import { CATALOG_TITLE_ID, titleIdOf, useOfferActions, type OfferActions } from "./useOfferActions";
import { readRefusalOf, useOfferList } from "./useOfferList";
import { branchName } from "../attention";
import { useBusinessBranches } from "../branch/useBusinessBranches";
import { useBusinessWords } from "../business-words";
import { ConfirmSheet } from "../ConfirmSheet";
import { branchesPath, branchPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState } from "../ProviderParts";
import { ProviderRefusalNotice } from "../ProviderRefusalNotice";
import { businessName, isKannadaName } from "../ProviderShell";
import { SuspendedBranchNotice } from "../suspension";
import { useBusiness } from "../useProviderBusiness";

// SCR-WP-09, a branch's products and services (ST-053 slice e1; design §38.2, §38.10, D-E6 to
// D-E11; UX E-UX3 to E-UX5, E-UX10, E-UX14, E-UX15; security S-77, S-78, S-81). The gate is
// API-40.6b's list for the route's business and API-40.4's business, never API-40.7 or the
// schedule (D-E7, S-77): a CATALOG_EDITOR reads neither. A branch missing from the list is not
// found (S-57); the offers' own 404 says the same. Row actions take ids only from the list's
// answer for the route's branch (S-81).

const PUBLISHED = "PUBLISHED";

export function CatalogPage({ branchId }: { branchId: string }) {
  const { business } = useBusiness();
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  const branches = useBusinessBranches(business.id, locale);
  const read = branches.read;
  if (read === null) return <LoadingState onRetry={branches.reload} />;
  const summary = read.status === "found" ? read.value.find((item) => item.id === branchId) : null;
  if (read.status !== "found" || summary === undefined || summary === null)
    return (
      <ProviderRefusalNotice
        refusal={read.status === "found" ? { status: "not-found" } : read}
        returnTo={pathname}
        onRetry={branches.reload}
      />
    );
  // A new tree for another branch: nothing searched or kept for one is kept for the next.
  return <CatalogDetails key={branchId} summary={summary} />;
}

function CatalogDetails({ summary }: { summary: BranchSummary }) {
  const { locale, session } = useProviderLocale();
  const { business } = useBusiness();
  const { kind } = useBusinessWords();
  const router = useRouter();
  const pathname = usePathname();
  const params = useSearchParams();
  const rights = catalogRightsOf(business, summary.status);
  // D-E6: an unmanaged business's prices and stock all read STALE, a draft's creator's too, so a
  // "needs confirming" filter would list every row. It follows the freshness, not `canWrite`.
  const choices = {
    categoryIds: business.categoryIds,
    isManaged: rights.isManaged,
    hasStock: kind === "general",
  };
  const notice = unmanagedNoticeOf(business);
  const [q, setQ] = useState<string | null>(null);
  const filter: OfferFilter = { ...filterOf(params, choices), q };
  const list = useOfferList(summary.id, filter);
  const [deleting, setDeleting] = useState<ProviderOffer | null>(null);
  // The filter whose count the status region is waiting to say (UX review 5).
  const [asked, setAsked] = useState<string | null>(null);
  const [now, setNow] = useState(() => Date.now());
  const rows = list.read?.status === "found" ? list.read.offers : [];
  const categoryName = useCategoryNames(
    [...business.categoryIds, ...rows.map((offer) => offer.categoryId)],
    locale,
  );
  const actions = useOfferActions(list, locale, (offer) => offerKindOf(categoryName, offer, kind));
  const name = branchName(summary, locale);
  useTabTitle(
    tpAs(locale, kind, "wp.catalog.pageTitle", {
      branch: isolated(name),
      business: isolated(businessName(business, locale)),
    }),
  );
  useReadOnFocus(() => {
    // D-E10: another tab or person may have changed the list; never during a write.
    if (actions.sending !== null) return;
    setNow(Date.now());
    list.reload();
  });

  useListResult({ asked, shown: askedOf(filter), list, say: actions.say, onSaid: setAsked });

  const apply = (next: OfferFilter) => {
    // UX review 5: what the filters found is said once the list is read for them.
    actions.say(null);
    setAsked(askedOf(next));
    setQ(next.q);
    router.replace(`${pathname}${queryOfFilter(next)}`, { scroll: false });
  };
  const canSeeBranch = canOpenBranch(business);
  const scope = { userId: session.user?.id ?? "", businessId: business.id, branchId: summary.id };
  // E2-UX14: "Add" for those who may create, above a list with rows; an empty list has its own.
  const canAdd = rights.canWrite;
  const isPublic = summary.status === PUBLISHED && business.publicationStatus === PUBLISHED;
  return (
    <>
      <p>
        {canSeeBranch ? (
          <Link href={branchPath(business.id, summary.id)}>
            {tp(locale, "wp.catalog.back", { branch: isolated(name) })}
          </Link>
        ) : (
          // S-77: a person without the branch's own permissions never opens its page.
          <Link href={branchesPath(business.id)}>{tp(locale, "wp.catalog.backToBranches")}</Link>
        )}
      </p>
      <h1 id={CATALOG_TITLE_ID} tabIndex={-1}>
        {tpAs(locale, kind, "wp.catalog.title")}:{" "}
        <bdi lang={isKannadaName(summary.nameKn, locale) ? "kn" : undefined}>{name}</bdi>
      </h1>
      <SuspendedBranchNotice business={business} branchStatus={summary.status} />
      {!isPublic && !rights.isSuspended && (
        <p className="notice">{tp(locale, "wp.catalog.notPublic")}</p>
      )}
      {notice !== null && !rights.isSuspended && (
        <p className="notice">{tpAs(locale, kind, notice)}</p>
      )}
      <SavedLine scope={scope} isWriting={actions.sending !== null} />
      {/* B18: a filter that finds nothing leaves the way to add, too. */}
      {canAdd && (rows.length > 0 || hasFilter(filter)) && (
        <AddLink scope={scope} isFirst={false} />
      )}
      <CatalogFilters
        filter={filter}
        choices={choices}
        categoryName={categoryName}
        onApply={apply}
      />
      <p role="status" className="catalog-status">
        {actions.sending !== null ? (
          tp(locale, "wp.catalog.saving")
        ) : actions.status === null ? null : (
          <SaidWords said={actions.status} locale={locale} />
        )}
      </p>
      <CatalogList
        list={list}
        filter={filter}
        addFirst={canAdd ? <AddLink scope={scope} isFirst /> : null}
        onClear={() => {
          apply(NO_FILTER);
          // The button goes with the filters; focus goes to the list's title, not the page.
          document.getElementById(CATALOG_TITLE_ID)?.focus();
        }}
        row={(offer) => (
          <OfferRow
            key={offer.id}
            offer={offer}
            rights={rights}
            categoryName={categoryName}
            actions={actions}
            now={now}
            onDelete={setDeleting}
          />
        )}
      />
      {deleting !== null && (
        // Mounted open, so the offer is always the one asked about; closing gives focus back.
        <ConfirmSheet
          isOpen
          title={
            <Titled
              text={tp(locale, "wp.catalog.deleteTitle")}
              name={offerNameOf(deleting, locale)}
            />
          }
          // Pause is offered instead only where it can be done (UX review 9).
          description={tp(
            locale,
            deleting.status === PUBLISHED ? "wp.catalog.deleteBodyPause" : "wp.catalog.deleteBody",
          )}
          keepLabel={tp(locale, "wp.catalog.keep")}
          confirmLabel={tp(locale, "wp.catalog.deleteConfirm")}
          canConfirm
          isSending={false}
          onKeep={() => setDeleting(null)}
          onConfirm={() => {
            // The sheet closes first and gives focus back; the answer then moves it (E-UX5).
            setDeleting(null);
            void actions.run("delete", deleting);
          }}
        />
      )}
    </>
  );
}

type OfferList = ReturnType<typeof useOfferList>;

type ListProps = {
  list: OfferList;
  filter: OfferFilter;
  /** "Add your first product or service", under an empty list, for those who may create. */
  addFirst: React.ReactNode;
  onClear: () => void;
  row: (offer: ProviderOffer) => React.ReactNode;
};

function CatalogList({ list, filter, addFirst, onClear, row }: ListProps) {
  const { locale } = useProviderLocale();
  const { kind } = useBusinessWords();
  const pathname = usePathname();
  const read = list.read;
  const firstNew = useFocusOnShown(read);
  if (read === null) return <LoadingState onRetry={list.reload} />;
  if (read.status !== "found") {
    const refusal = readRefusalOf(read);
    return <ProviderRefusalNotice refusal={refusal} returnTo={pathname} onRetry={list.reload} />;
  }
  if (read.offers.length === 0)
    return hasFilter(filter) ? (
      <>
        <p>{tp(locale, "wp.catalog.emptyFiltered")}</p>
        <button type="button" onClick={onClear}>
          {tp(locale, "wp.catalog.clearFilters")}
        </button>
      </>
    ) : (
      <>
        <p>{tpAs(locale, kind, "wp.catalog.empty")}</p>
        {addFirst}
      </>
    );
  const column = (key: ProviderCopyKey) => (
    <th role="columnheader" scope="col">
      {tpAs(locale, kind, key)}
    </th>
  );
  return (
    <>
      <table className="branch-table catalog-table" role="table">
        <caption>{tpAs(locale, kind, "wp.catalog.caption")}</caption>
        <thead role="rowgroup">
          <tr role="row">
            {column("wp.catalog.column.item")}
            {column("wp.catalog.price")}
            {column("wp.catalog.column.stock")}
            {column("wp.catalog.filter.status")}
          </tr>
        </thead>
        <tbody role="rowgroup">{read.offers.map(row)}</tbody>
      </table>
      {list.hasMoreFailed && <p role="alert">{tp(locale, "wp.catalog.moreFailed")}</p>}
      {list.showMore !== null && (
        <button
          type="button"
          aria-busy={list.isLoadingMore || undefined}
          // Disabled while on its way: one page at a time, never the same page twice.
          disabled={list.isLoadingMore}
          onClick={() => {
            firstNew.current = read.offers.length;
            list.showMore?.();
          }}
        >
          {tp(locale, "wp.catalog.showMore")}
        </button>
      )}
    </>
  );
}

/**
 * UX review 5: after Show more, focus goes to the first row it added, since the button may
 * go with the last page.
 */
function useFocusOnShown(read: OfferList["read"]) {
  const firstNew = useRef<number | null>(null);
  useEffect(() => {
    const from = firstNew.current;
    if (from === null || read?.status !== "found" || read.offers.length <= from) return;
    firstNew.current = null;
    document.getElementById(titleIdOf(read.offers[from].id))?.focus();
  }, [read]);
  return firstNew;
}

/** A filter as the page and the URL hold it: the URL's choices and the search kept apart. */
const askedOf = (filter: OfferFilter) => `${queryOfFilter(filter)}|${filter.q ?? ""}`;

type ListResult = {
  /** The filter asked for, until its count is said; null when nothing waits. */
  asked: string | null;
  /** The filter the list is read for now: the URL's may still be the last one's. */
  shown: string;
  list: OfferList;
  say: OfferActions["say"];
  onSaid: (asked: null) => void;
};

/**
 * Says how many rows the filters found (4.1.3), once the list is read for the filter asked:
 * until the URL holds it, the list is still the last filter's. A refusal says itself.
 */
function useListResult({ asked, shown, list, say, onSaid }: ListResult) {
  const read = list.read;
  const hasMore = list.showMore !== null;
  useEffect(() => {
    if (asked === null || asked !== shown || read === null) return;
    onSaid(null);
    if (read.status !== "found") return;
    const count = read.offers.length;
    const said: Said =
      count === 0
        ? { key: "wp.catalog.emptyFiltered" }
        : { key: hasMore ? "wp.catalog.shownMore" : "wp.catalog.shown", values: { count } };
    say(said);
  }, [asked, shown, read, hasMore, say, onSaid]);
}

/** Calls `onFocus` when the person comes back to the tab (D-E10). */
function useReadOnFocus(onFocus: () => void) {
  const latest = useRef(onFocus);
  latest.current = onFocus;
  useEffect(() => {
    const listener = () => latest.current();
    window.addEventListener("focus", listener);
    return () => window.removeEventListener("focus", listener);
  }, [latest]);
}
