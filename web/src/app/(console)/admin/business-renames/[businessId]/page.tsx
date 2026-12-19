"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useRef } from "react";
import { when } from "@/components/admin/branches/format";
import { FORM_COPY } from "@/components/admin/branches/labels";
import {
  RENAME_COPY,
  RENAME_REFUSAL_TEXT,
  RENAME_RETRY_LABELS,
  RENAMES_PATH,
  renamePath,
} from "@/components/admin/renames/labels";
import { RenameDecisionForm } from "@/components/admin/renames/RenameDecisionForm";
import { useRenameItem, type RenameItemState } from "@/components/admin/renames/useRenameItem";
import { StaffRefusalNotice } from "@/components/admin/StaffRefusalNotice";
import type { BranchRefusal } from "@/lib/branch-review-api";
import type { RenameItem, RenameNames } from "@/lib/business-rename-api";
import { signInHref } from "@/lib/returnTo";

// ST-053 slice b0b (§21.3, §22.2, DEC-056): one waiting rename, its public facts, and the
// decision. The frame follows the branch checks' item pages (slice 5, FlaggedItemPage).

export default function NameCheckPage() {
  const { businessId } = useParams<{ businessId: string }>();
  const state = useRenameItem(businessId);
  const pagePath = renamePath(businessId);
  const { session, loaded } = state;
  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>{RENAME_COPY.itemTitle}</h1>
        <p>
          <Link href={signInHref("en", pagePath)}>Sign in</Link> {RENAME_COPY.guest}
        </p>
      </main>
    );
  }
  if (loaded === null) return <main aria-busy="true">{RENAME_COPY.loadingItem}</main>;
  const backLink = (
    <p>
      <Link href={RENAMES_PATH}>{RENAME_COPY.back}</Link>
    </p>
  );
  if (loaded.status === "refused") {
    return (
      <main>
        <h1>{RENAME_COPY.itemTitle}</h1>
        <Refusal refusal={loaded.refusal} pagePath={pagePath} onRetry={state.reload} />
        {backLink}
      </main>
    );
  }
  return (
    <main>
      {backLink}
      <h1>
        {RENAME_COPY.itemTitle}: {loaded.value.pending.displayName}
      </h1>
      <NameCheck item={loaded.value} state={state} pagePath={pagePath} />
    </main>
  );
}

type RefusalProps = {
  refusal: BranchRefusal;
  pagePath: string;
  onRetry: () => void;
};

function Refusal({ refusal, pagePath, onRetry }: RefusalProps) {
  return (
    <StaffRefusalNotice
      refusal={refusal}
      returnTo={pagePath}
      texts={RENAME_REFUSAL_TEXT}
      retryLabels={RENAME_RETRY_LABELS}
      onRetry={onRetry}
    />
  );
}

function NameCheck({
  item,
  state,
  pagePath,
}: {
  item: RenameItem;
  state: RenameItemState;
  pagePath: string;
}) {
  return (
    <>
      <dl>
        <dt>{RENAME_COPY.current}</dt>
        <dd>
          <Names names={item.current} />
        </dd>
        <dt>{RENAME_COPY.pending}</dt>
        <dd>
          <Names names={item.pending} />
        </dd>
        <dt>{RENAME_COPY.requestedAt}</dt>
        <dd>
          {when(item.requestedAt)}. {RENAME_COPY.requester}
        </dd>
        <dt>{RENAME_COPY.categories}</dt>
        <dd>{item.categories.join(", ")}</dd>
        <dt>{RENAME_COPY.localities}</dt>
        <dd>
          {item.localities.length === 0 ? RENAME_COPY.noLocalities : item.localities.join(", ")}
        </dd>
        <dt>{RENAME_COPY.branches}</dt>
        <dd>{item.branchCount}</dd>
        {item.previous !== null && (
          <>
            <dt>{RENAME_COPY.previous}</dt>
            <dd>
              <Names names={item.previous} /> {RENAME_COPY.replacedAt}{" "}
              {when(item.previous.replacedAt)}.
            </dd>
          </>
        )}
      </dl>
      <p>{RENAME_COPY.impersonation}</p>
      {state.saved !== null ? (
        <Saved
          line={state.saved === "APPROVE" ? RENAME_COPY.doneApprove : RENAME_COPY.doneReject}
        />
      ) : (
        <>
          {state.actionRefusal !== null && (
            <Refusal refusal={state.actionRefusal} pagePath={pagePath} onRetry={state.reload} />
          )}
          <RenameDecisionForm
            isSending={state.isSending}
            onDecide={(decision) => state.send(item, decision)}
          />
        </>
      )}
    </>
  );
}

function Names({ names }: { names: RenameNames }) {
  return (
    <>
      {names.displayName} ({RENAME_COPY.kannada}:{" "}
      <span lang="kn">{names.displayNameKn ?? RENAME_COPY.noKannada}</span>)
    </>
  );
}

/** Once saved, the outcome replaces the form: nothing waits now, so the page doesn't read again. */
function Saved({ line }: { line: string }) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), []);
  return (
    <section aria-labelledby="decision-saved-heading" role="status">
      <h2 id="decision-saved-heading" ref={heading} tabIndex={-1}>
        {FORM_COPY.saved}
      </h2>
      <p>{line}</p>
      <p>
        <Link href={RENAMES_PATH}>{RENAME_COPY.back}</Link>
      </p>
    </section>
  );
}
