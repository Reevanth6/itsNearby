"use client";

import Link from "next/link";
import { useEffect, useRef, type ReactNode } from "react";
import { signInHref } from "@/lib/returnTo";
import { StaffRefusalNotice } from "../StaffRefusalNotice";
import { BRANCH_REFUSAL_TEXT, BRANCH_RETRY_LABELS, FORM_COPY } from "./labels";
import { BRANCHES_PATH } from "./paths";
import type { FlaggedItem } from "./useFlaggedItem";

// The frame of an item page (ST-051 slice 5, §29): the session, the read, a refusal, and once the
// item is found, the page's own content.

type Named = { branchName: string; businessName: string };

type Props<T extends Named> = {
  flagged: FlaggedItem<T>;
  pagePath: string;
  children: (item: T) => ReactNode;
};

const UNNAMED_TITLE = "Branch to check";

export function FlaggedItemPage<T extends Named>({ flagged, pagePath, children }: Props<T>) {
  const { session, loaded } = flagged;
  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>{UNNAMED_TITLE}</h1>
        <p>
          <Link href={signInHref("en", pagePath)}>Sign in</Link> to check this branch.
        </p>
      </main>
    );
  }
  if (loaded === null) return <main aria-busy="true">Loading the branch…</main>;
  const backLink = (
    <p>
      <Link href={BRANCHES_PATH}>{FORM_COPY.back}</Link>
    </p>
  );
  if (loaded.status === "refused") {
    return (
      <main>
        <h1>{UNNAMED_TITLE}</h1>
        <StaffRefusalNotice
          refusal={loaded.refusal}
          returnTo={pagePath}
          texts={BRANCH_REFUSAL_TEXT}
          retryLabels={BRANCH_RETRY_LABELS}
          onRetry={flagged.reload}
        />
        {backLink}
      </main>
    );
  }
  return (
    <main>
      {backLink}
      <h1>
        {loaded.value.branchName}, {loaded.value.businessName}
      </h1>
      {children(loaded.value)}
    </main>
  );
}

type DecisionProps<T> = {
  flagged: FlaggedItem<T>;
  pagePath: string;
  /** The line under "Decision saved": what changed (§29). */
  savedLine: string | null;
  form: ReactNode;
};

/**
 * The decision, or once it is saved, the outcome in its place (§29): the flag is gone, so the page
 * doesn't read the item again (it would answer "no longer needs a check").
 */
export function DecisionArea<T>({ flagged, pagePath, savedLine, form }: DecisionProps<T>) {
  if (savedLine !== null) return <DecisionSaved line={savedLine} />;
  return (
    <>
      {flagged.actionRefusal !== null && (
        <StaffRefusalNotice
          refusal={flagged.actionRefusal}
          returnTo={pagePath}
          texts={BRANCH_REFUSAL_TEXT}
          retryLabels={BRANCH_RETRY_LABELS}
          onRetry={flagged.reload}
        />
      )}
      {form}
    </>
  );
}

function DecisionSaved({ line }: { line: string }) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), []);
  return (
    <section aria-labelledby="decision-saved-heading" role="status">
      <h2 id="decision-saved-heading" ref={heading} tabIndex={-1}>
        {FORM_COPY.saved}
      </h2>
      <p>{line}</p>
      <p>
        <Link href={BRANCHES_PATH}>{FORM_COPY.back}</Link>
      </p>
    </section>
  );
}
