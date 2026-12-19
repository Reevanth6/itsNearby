"use client";

import { useEffect, useRef, useState, type ReactNode, type Ref } from "react";
import type { BranchOutcome, BranchRefusal, ReviewPage } from "@/lib/branch-review-api";
import { StaffRefusalNotice } from "../StaffRefusalNotice";
import { BRANCH_REFUSAL_TEXT, BRANCH_RETRY_LABELS, LIST_COPY } from "./labels";

// One list of flagged branches on /admin/branches (ST-051 slice 5, UX §29): its own loading,
// empty, refusal and "Show more" states, so a refusal or an empty list in one list never hides the
// other.

export type Listing<T> =
  | {
      items: T[];
      nextCursor: string | null;
      moreRefusal?: BranchRefusal;
      /** After "Show more": where the first row of that page is, so focus can follow (§29). */
      firstNewIndex?: number;
    }
  | { refusal: BranchRefusal }
  | null;

export type ReviewList<T> = {
  listing: Listing<T>;
  isLoadingMore: boolean;
  loadMore: (items: T[], cursor: string) => Promise<void>;
  reload: () => void;
};

type ListPage<T> = (cursor: string | null) => Promise<BranchOutcome<ReviewPage<T>>>;

export function useReviewList<T>(isSignedIn: boolean, list: ListPage<T>): ReviewList<T> {
  const [listing, setListing] = useState<Listing<T>>(null);
  const [isLoadingMore, setIsLoadingMore] = useState(false);
  const [reloads, setReloads] = useState(0);
  // Which listing a "Show more" answer belongs to: ending a listing (a reload, signing out, leaving
  // the page) moves it on, so a late page can't be added to the new list (CS-40).
  const listingGeneration = useRef(0);

  useEffect(() => {
    if (!isSignedIn) return;
    let isCurrent = true;
    setListing(null);
    setIsLoadingMore(false);
    void list(null).then((next) => {
      if (isCurrent) setListing(next.status === "done" ? next.value : { refusal: next.refusal });
    });
    return () => {
      isCurrent = false;
      listingGeneration.current += 1;
    };
  }, [isSignedIn, list, reloads]);

  async function loadMore(items: T[], cursor: string) {
    const generation = listingGeneration.current;
    setIsLoadingMore(true);
    const next = await list(cursor);
    if (generation !== listingGeneration.current) return;
    setIsLoadingMore(false);
    setListing(
      next.status === "done"
        ? {
            items: [...items, ...next.value.items],
            nextCursor: next.value.nextCursor,
            firstNewIndex: items.length,
          }
        : { items, nextCursor: cursor, moreRefusal: next.refusal, firstNewIndex: items.length },
    );
  }

  return { listing, isLoadingMore, loadMore, reload: () => setReloads((count) => count + 1) };
}

/** True once a list has answered with nothing in it and nothing more to read. */
export function isEmptyListing<T>(listing: Listing<T>): boolean {
  return (
    listing !== null &&
    !("refusal" in listing) &&
    listing.items.length === 0 &&
    listing.nextCursor === null
  );
}

type Props<T> = {
  id: string;
  title: string;
  caption: string;
  loadingText: string;
  emptyText: string;
  columns: readonly string[];
  returnTo: string;
  list: ReviewList<T>;
  keyOf: (item: T) => string;
  /** One row: the branch cell is a `th scope="row"` holding the link, which takes `linkRef`. */
  renderRow: (item: T, linkRef: Ref<HTMLAnchorElement> | undefined) => ReactNode;
  /** The refusals in the words of what the list holds; the branch checks' by default. */
  refusalTexts?: Readonly<Record<BranchRefusal, string>>;
  retryLabels?: Readonly<Partial<Record<BranchRefusal, string>>>;
};

export function ReviewSection<T>(props: Props<T>) {
  const { id, title, list } = props;
  return (
    <section aria-labelledby={id}>
      <h2 id={id}>{title}</h2>
      <SectionBody {...props} listing={list.listing} />
    </section>
  );
}

function SectionBody<T>(props: Props<T> & { listing: Listing<T> }) {
  const { listing, list, returnTo } = props;
  const texts = props.refusalTexts ?? BRANCH_REFUSAL_TEXT;
  const moreButton = useRef<HTMLButtonElement>(null);
  const firstNewLink = useRef<HTMLAnchorElement>(null);

  // §29: after "Show more", focus stays on the button, or moves to the first new row when the
  // button goes away.
  useEffect(() => {
    if (listing === null || "refusal" in listing || listing.firstNewIndex === undefined) return;
    if (listing.nextCursor !== null) moreButton.current?.focus();
    else firstNewLink.current?.focus();
  }, [listing]);

  if (listing === null) return <p aria-busy="true">{props.loadingText}</p>;
  if ("refusal" in listing) {
    return (
      <StaffRefusalNotice
        refusal={listing.refusal}
        returnTo={returnTo}
        texts={texts}
        retryLabels={props.retryLabels ?? BRANCH_RETRY_LABELS}
        onRetry={list.reload}
      />
    );
  }
  if (listing.items.length === 0 && listing.nextCursor === null) return <p>{props.emptyText}</p>;
  return (
    <>
      <table>
        <caption>{props.caption}</caption>
        <thead>
          <tr>
            {props.columns.map((column) => (
              <th key={column} scope="col">
                {column}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {listing.items.map((item, index) => (
            <tr key={props.keyOf(item)}>
              {props.renderRow(item, index === listing.firstNewIndex ? firstNewLink : undefined)}
            </tr>
          ))}
        </tbody>
      </table>
      {listing.moreRefusal !== undefined && (
        <StaffRefusalNotice
          refusal={listing.moreRefusal}
          returnTo={returnTo}
          texts={texts}
          retryLabels={{}}
        />
      )}
      {listing.nextCursor !== null && (
        <button
          ref={moreButton}
          type="button"
          disabled={list.isLoadingMore}
          onClick={() => list.loadMore(listing.items, listing.nextCursor as string)}
        >
          {list.isLoadingMore ? LIST_COPY.loadingMore : LIST_COPY.more}
        </button>
      )}
    </>
  );
}
