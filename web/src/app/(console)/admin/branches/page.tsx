"use client";

import Link from "next/link";
import { useEffect } from "react";
import { distanceOf, when } from "@/components/admin/branches/format";
import {
  LIST_COPY,
  NONE,
  NOT_MEASURED,
  REASON_LABELS,
  STATUS_LABELS,
  labelOf,
} from "@/components/admin/branches/labels";
import { BRANCHES_PATH, contactPath, locationPath } from "@/components/admin/branches/paths";
import {
  ReviewSection,
  isEmptyListing,
  useReviewList,
} from "@/components/admin/branches/ReviewSection";
import { restoreSession, useSession } from "@/lib/auth";
import { listContacts, listLocations } from "@/lib/branch-review-api";
import { signInHref } from "@/lib/returnTo";

// ST-051 slice 5 (§26.5, §29): the flagged shop locations and phone changes, oldest flag first,
// each list on its own. Client-rendered; the API enforces the staff roles and the staff factor.

export default function BranchesToCheckPage() {
  const session = useSession();
  const isSignedIn = session.status === "signed-in";
  const locations = useReviewList(isSignedIn, listLocations);
  const contacts = useReviewList(isSignedIn, listContacts);

  useEffect(() => {
    void restoreSession();
  }, []);

  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>{LIST_COPY.title}</h1>
        <p>
          <Link href={signInHref("en", BRANCHES_PATH)}>Sign in</Link> {LIST_COPY.guest}
        </p>
      </main>
    );
  }

  return (
    <main>
      <h1>{LIST_COPY.title}</h1>
      <p>{LIST_COPY.intro}</p>
      {isEmptyListing(locations.listing) && isEmptyListing(contacts.listing) && (
        <p>{LIST_COPY.bothEmpty}</p>
      )}
      <ReviewSection
        id="locations-heading"
        title={LIST_COPY.locations.title}
        caption={LIST_COPY.locations.caption}
        loadingText={LIST_COPY.locations.loading}
        emptyText={LIST_COPY.locations.empty}
        columns={LIST_COPY.locations.columns}
        returnTo={BRANCHES_PATH}
        list={locations}
        keyOf={(item) => item.branchId}
        renderRow={(item, linkRef) => (
          <>
            <th scope="row">
              <Link ref={linkRef} href={locationPath(item.branchId)}>
                {item.branchName}
              </Link>
            </th>
            <td>{item.businessName}</td>
            <td>{labelOf(STATUS_LABELS, item.status)}</td>
            <td>{labelOf(REASON_LABELS, item.reason)}</td>
            <td>{item.distanceMetres === null ? NOT_MEASURED : distanceOf(item.distanceMetres)}</td>
            <td>{when(item.flaggedSince)}</td>
            <td>{item.changesIn30Days}</td>
          </>
        )}
      />
      <ReviewSection
        id="contacts-heading"
        title={LIST_COPY.contacts.title}
        caption={LIST_COPY.contacts.caption}
        loadingText={LIST_COPY.contacts.loading}
        emptyText={LIST_COPY.contacts.empty}
        columns={LIST_COPY.contacts.columns}
        returnTo={BRANCHES_PATH}
        list={contacts}
        keyOf={(item) => item.branchId}
        renderRow={(item, linkRef) => (
          <>
            <th scope="row">
              <Link ref={linkRef} href={contactPath(item.branchId)}>
                {item.branchName}
              </Link>
            </th>
            <td>{item.businessName}</td>
            <td>{item.phones.length === 0 ? NONE : item.phones.join(", ")}</td>
            <td>{when(item.flaggedSince)}</td>
            <td>{item.changesIn30Days}</td>
          </>
        )}
      />
    </main>
  );
}
