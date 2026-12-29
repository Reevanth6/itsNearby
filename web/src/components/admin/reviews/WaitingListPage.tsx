"use client";

import Link from "next/link";
import { useEffect, type ReactNode, type Ref } from "react";
import { ReviewSection, useReviewList } from "@/components/admin/branches/ReviewSection";
import { restoreSession, useSession } from "@/lib/auth";
import type { BusinessReview, WaitingItem } from "@/lib/business-review-api";
import { signInHref } from "@/lib/returnTo";
import type { ReviewCopy } from "./copy";

// The list of waiting names (ST-053 slice b0b, §21.3) or websites (ST-121), oldest request first.
// Client-rendered; the API enforces the staff roles and the staff factor.

export type ListCopy = ReviewCopy & {
  title: string;
  intro: string;
  caption: string;
  columns: readonly string[];
  loading: string;
  empty: string;
};

type Props<T extends WaitingItem> = {
  copy: ListCopy;
  /** The heading's id in the page. */
  id: string;
  list: BusinessReview<T>["list"];
  renderRow: (item: T, linkRef: Ref<HTMLAnchorElement> | undefined) => ReactNode;
};

export function WaitingListPage<T extends WaitingItem>({ copy, id, list, renderRow }: Props<T>) {
  const session = useSession();
  const items = useReviewList(session.status === "signed-in", list);

  useEffect(() => {
    void restoreSession();
  }, []);

  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>{copy.title}</h1>
        <p>
          <Link href={signInHref("en", copy.listPath)}>Sign in</Link> {copy.guest}
        </p>
      </main>
    );
  }

  return (
    <main>
      <h1>{copy.title}</h1>
      <p>{copy.intro}</p>
      <ReviewSection
        id={id}
        title={copy.title}
        caption={copy.caption}
        loadingText={copy.loading}
        emptyText={copy.empty}
        columns={copy.columns}
        returnTo={copy.listPath}
        list={items}
        refusalTexts={copy.refusals}
        retryLabels={copy.retryLabels}
        keyOf={(item) => item.businessId}
        renderRow={renderRow}
      />
    </main>
  );
}
