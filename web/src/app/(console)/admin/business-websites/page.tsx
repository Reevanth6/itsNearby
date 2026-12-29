"use client";

import Link from "next/link";
import { when } from "@/components/admin/branches/format";
import { itemPathOf } from "@/components/admin/reviews/copy";
import { WaitingListPage } from "@/components/admin/reviews/WaitingListPage";
import { WEBSITE_COPY, WEBSITES_PATH } from "@/components/admin/websites/labels";
import { listWebsites } from "@/lib/business-website-api";

// ST-121 (design §8; DEC-107): verified businesses' links waiting for staff, oldest request first.
// The links are text here: they are opened from the item's page, beside the guidance.

export default function WebsitesToCheckPage() {
  return (
    <WaitingListPage
      copy={WEBSITE_COPY}
      id="websites-heading"
      list={listWebsites}
      renderRow={(item, linkRef) => (
        <>
          <th scope="row">
            <Link ref={linkRef} href={itemPathOf(WEBSITES_PATH, item.businessId)}>
              {item.displayName}
            </Link>
          </th>
          <td className="address-text">{item.pending.url}</td>
          <td className="address-text">{item.current?.url ?? WEBSITE_COPY.none}</td>
          <td>{when(item.requestedAt)}</td>
        </>
      )}
    />
  );
}
