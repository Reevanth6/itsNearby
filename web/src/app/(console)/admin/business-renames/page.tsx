"use client";

import Link from "next/link";
import { when } from "@/components/admin/branches/format";
import { RENAME_COPY, RENAMES_PATH } from "@/components/admin/renames/labels";
import { itemPathOf } from "@/components/admin/reviews/copy";
import { WaitingListPage } from "@/components/admin/reviews/WaitingListPage";
import { listRenames } from "@/lib/business-rename-api";

// ST-053 slice b0b (§21.3, §21.4): verified businesses' new names waiting for staff, oldest
// request first.

export default function NamesToCheckPage() {
  return (
    <WaitingListPage
      copy={RENAME_COPY}
      id="renames-heading"
      list={listRenames}
      renderRow={(item, linkRef) => (
        <>
          <th scope="row">
            <Link ref={linkRef} href={itemPathOf(RENAMES_PATH, item.businessId)}>
              {item.pending.displayName}
            </Link>
          </th>
          <td>{item.current.displayName}</td>
          <td>{when(item.requestedAt)}</td>
          <td>{item.branchCount}</td>
        </>
      )}
    />
  );
}
