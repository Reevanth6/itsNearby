"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useRef, type ReactNode } from "react";
import { when } from "@/components/admin/branches/format";
import { FORM_COPY } from "@/components/admin/branches/labels";
import { StaffRefusalNotice } from "@/components/admin/StaffRefusalNotice";
import type { BranchRefusal } from "@/lib/branch-review-api";
import type { BusinessReview, WaitingItem } from "@/lib/business-review-api";
import { signInHref } from "@/lib/returnTo";
import { FACTS_COPY, itemPathOf, type ReviewCopy } from "./copy";
import { ReviewDecisionForm } from "./ReviewDecisionForm";
import { useWaitingItem, type WaitingItemState } from "./useWaitingItem";

// The page of one waiting name or website (ST-053 slice b0b, §21.3; ST-121 design §8): the session,
// the read, a refusal, and once the item is found, its facts and the decision.

type Props<T extends WaitingItem> = {
  copy: ReviewCopy;
  review: Pick<BusinessReview<T>, "find" | "decide">;
  /** What the heading names once the item is read. */
  titleOf: (item: T) => string;
  /** The first rows of the facts: what customers see, and what the owner asked for. */
  askedFor: (item: T) => ReactNode;
  /** More rows after the shared ones. */
  moreFacts?: (item: T) => ReactNode;
  guidance: string;
};

export function WaitingItemPage<T extends WaitingItem>(props: Props<T>) {
  const { copy } = props;
  const { businessId } = useParams<{ businessId: string }>();
  const state = useWaitingItem(businessId, props.review);
  const pagePath = itemPathOf(copy.listPath, businessId);
  const { session, loaded } = state;
  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>{copy.itemTitle}</h1>
        <p>
          <Link href={signInHref("en", pagePath)}>Sign in</Link> {copy.guest}
        </p>
      </main>
    );
  }
  if (loaded === null) return <main aria-busy="true">{copy.loadingItem}</main>;
  if (loaded.status === "refused") {
    return (
      <main>
        <h1>{copy.itemTitle}</h1>
        <Refusal copy={copy} refusal={loaded.refusal} pagePath={pagePath} onRetry={state.reload} />
        <BackLink copy={copy} />
      </main>
    );
  }
  const item = loaded.value;
  return (
    <main>
      <BackLink copy={copy} />
      <h1>
        {copy.itemTitle}: {props.titleOf(item)}
      </h1>
      <dl>
        {props.askedFor(item)}
        <SharedFacts item={item} />
        {props.moreFacts?.(item)}
      </dl>
      <p>{props.guidance}</p>
      <Decision copy={copy} item={item} state={state} pagePath={pagePath} />
    </main>
  );
}

function BackLink({ copy }: { copy: ReviewCopy }) {
  return (
    <p>
      <Link href={copy.listPath}>{copy.back}</Link>
    </p>
  );
}

function SharedFacts({ item }: { item: WaitingItem }) {
  return (
    <>
      <dt>{FACTS_COPY.requestedAt}</dt>
      <dd>
        {when(item.requestedAt)}. {FACTS_COPY.requester}
      </dd>
      <dt>{FACTS_COPY.categories}</dt>
      <dd>{item.categories.join(", ")}</dd>
      <dt>{FACTS_COPY.localities}</dt>
      <dd>{item.localities.length === 0 ? FACTS_COPY.noLocalities : item.localities.join(", ")}</dd>
      <dt>{FACTS_COPY.branches}</dt>
      <dd>{item.branchCount}</dd>
    </>
  );
}

function Decision<T extends WaitingItem>(props: {
  copy: ReviewCopy;
  item: T;
  state: WaitingItemState<T>;
  pagePath: string;
}) {
  const { copy, item, state, pagePath } = props;
  if (state.saved !== null) {
    const line = state.saved === "APPROVE" ? copy.doneApprove : copy.doneReject;
    return <Saved copy={copy} line={line} />;
  }
  return (
    <>
      {state.actionRefusal !== null && (
        <Refusal
          copy={copy}
          refusal={state.actionRefusal}
          pagePath={pagePath}
          onRetry={state.reload}
        />
      )}
      <ReviewDecisionForm
        copy={copy}
        isSending={state.isSending}
        onDecide={(decision) => void state.send(item, decision)}
      />
    </>
  );
}

function Refusal(props: {
  copy: ReviewCopy;
  refusal: BranchRefusal;
  pagePath: string;
  onRetry: () => void;
}) {
  return (
    <StaffRefusalNotice
      refusal={props.refusal}
      returnTo={props.pagePath}
      texts={props.copy.refusals}
      retryLabels={props.copy.retryLabels}
      onRetry={props.onRetry}
    />
  );
}

/** Once saved, the outcome replaces the form: nothing waits now, so the page doesn't read again. */
function Saved({ copy, line }: { copy: ReviewCopy; line: string }) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), []);
  return (
    <section aria-labelledby="decision-saved-heading" role="status">
      <h2 id="decision-saved-heading" ref={heading} tabIndex={-1}>
        {FORM_COPY.saved}
      </h2>
      <p>{line}</p>
      <BackLink copy={copy} />
    </section>
  );
}
