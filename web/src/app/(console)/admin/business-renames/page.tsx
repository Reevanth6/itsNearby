"use client";

import Link from "next/link";
import { useEffect } from "react";
import { when } from "@/components/admin/branches/format";
import { ReviewSection, useReviewList } from "@/components/admin/branches/ReviewSection";
import {
  RENAME_COPY,
  RENAME_REFUSAL_TEXT,
  RENAME_RETRY_LABELS,
  RENAMES_PATH,
  renamePath,
} from "@/components/admin/renames/labels";
import { restoreSession, useSession } from "@/lib/auth";
import { listRenames } from "@/lib/business-rename-api";
import { signInHref } from "@/lib/returnTo";

// ST-053 slice b0b (§21.3, §21.4): verified businesses' new names waiting for staff, oldest
// request first. Client-rendered; the API enforces the staff roles and the staff factor.

export default function NamesToCheckPage() {
  const session = useSession();
  const renames = useReviewList(session.status === "signed-in", listRenames);

  useEffect(() => {
    void restoreSession();
  }, []);

  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>{RENAME_COPY.title}</h1>
        <p>
          <Link href={signInHref("en", RENAMES_PATH)}>Sign in</Link> {RENAME_COPY.guest}
        </p>
      </main>
    );
  }

  return (
    <main>
      <h1>{RENAME_COPY.title}</h1>
      <p>{RENAME_COPY.intro}</p>
      <ReviewSection
        id="renames-heading"
        title={RENAME_COPY.title}
        caption={RENAME_COPY.caption}
        loadingText={RENAME_COPY.loading}
        emptyText={RENAME_COPY.empty}
        columns={RENAME_COPY.columns}
        returnTo={RENAMES_PATH}
        list={renames}
        refusalTexts={RENAME_REFUSAL_TEXT}
        retryLabels={RENAME_RETRY_LABELS}
        keyOf={(item) => item.businessId}
        renderRow={(item, linkRef) => (
          <>
            <th scope="row">
              <Link ref={linkRef} href={renamePath(item.businessId)}>
                {item.pending.displayName}
              </Link>
            </th>
            <td>{item.current.displayName}</td>
            <td>{when(item.requestedAt)}</td>
            <td>{item.branchCount}</td>
          </>
        )}
      />
    </main>
  );
}
