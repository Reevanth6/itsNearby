"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { GrievanceRefusalNotice } from "@/components/admin/grievances/GrievanceRefusalNotice";
import {
  DUE,
  GRIEVANCE_CATEGORY_LABELS,
  GRIEVANCE_SLA_LABELS,
  GRIEVANCE_STATUS_LABELS,
} from "@/components/admin/grievances/labels";
import { SlaState } from "@/components/admin/SlaState";
import { labelOf } from "@/components/admin/verification/labels";
import { restoreSession, useSession } from "@/lib/auth";
import {
  listGrievances,
  type GrievanceFilter,
  type GrievanceRefusal,
  type GrievanceSummary,
} from "@/lib/grievance-admin-api";
import { signInHref } from "@/lib/returnTo";

// ST-080 slice 3b (API-90.21, OPS-01.7, LEG-01): the grievance queue, oldest resolve date first.
// Client-rendered; the API enforces the staff roles, the staff factor and conflicts of interest.

const PAGE_PATH = "/admin/grievances";

type Listing =
  | { items: GrievanceSummary[]; nextCursor: string | null; moreRefusal?: GrievanceRefusal }
  | { refusal: GrievanceRefusal }
  | null;

export default function GrievanceQueuePage() {
  const session = useSession();
  const [filter, setFilter] = useState<GrievanceFilter>({ status: "", isBreachedOnly: false });
  const [listing, setListing] = useState<Listing>(null);
  const [isLoadingMore, setIsLoadingMore] = useState(false);
  // A late "Show more" answer of an old filter can't replace the new list (CS-40).
  const listingGeneration = useRef(0);

  useEffect(() => {
    void restoreSession();
  }, []);

  useEffect(() => {
    if (session.status !== "signed-in") return;
    let isCurrent = true;
    setListing(null);
    setIsLoadingMore(false);
    void listGrievances(filter, null).then((next) => {
      if (isCurrent) setListing(next.status === "done" ? next.value : { refusal: next.refusal });
    });
    return () => {
      isCurrent = false;
      listingGeneration.current += 1;
    };
  }, [session.status, filter]);

  async function loadMore(items: GrievanceSummary[], cursor: string) {
    const generation = listingGeneration.current;
    setIsLoadingMore(true);
    const next = await listGrievances(filter, cursor);
    if (generation !== listingGeneration.current) return;
    setIsLoadingMore(false);
    setListing(
      next.status === "done"
        ? { items: [...items, ...next.value.items], nextCursor: next.value.nextCursor }
        : { items, nextCursor: cursor, moreRefusal: next.refusal },
    );
  }

  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>Grievances</h1>
        <p>
          <Link href={signInHref("en", PAGE_PATH)}>Sign in</Link> to handle grievances.
        </p>
      </main>
    );
  }

  return (
    <main>
      <h1>Grievances</h1>
      <form className="case-filters" onSubmit={(event) => event.preventDefault()}>
        <label>
          Status
          <select
            value={filter.status}
            onChange={(event) => setFilter({ ...filter, status: event.target.value })}
          >
            <option value="">Open and closed</option>
            {Object.entries(GRIEVANCE_STATUS_LABELS).map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </select>
        </label>
        <label>
          <input
            type="checkbox"
            checked={filter.isBreachedOnly}
            onChange={(event) => setFilter({ ...filter, isBreachedOnly: event.target.checked })}
          />
          Overdue only
        </label>
      </form>
      <TicketList
        listing={listing}
        myId={session.user.id}
        isLoadingMore={isLoadingMore}
        onMore={loadMore}
      />
    </main>
  );
}

type TicketListProps = {
  listing: Listing;
  myId: string;
  isLoadingMore: boolean;
  onMore: (items: GrievanceSummary[], cursor: string) => void;
};

/** The due date that matters now: the acknowledgement while one is owed, else the resolution. */
function Due({ item }: { item: GrievanceSummary }) {
  const [text, by, sla] =
    item.acknowledgeSla === null
      ? (["Resolve by", item.resolveBy, item.resolveSla] as const)
      : (["Acknowledge by", item.acknowledgeBy, item.acknowledgeSla] as const);
  return (
    <>
      {text} {DUE.format(new Date(by))} <SlaState state={sla} label={GRIEVANCE_SLA_LABELS[sla]} />
    </>
  );
}

function TicketList({ listing, myId, isLoadingMore, onMore }: TicketListProps) {
  if (listing === null) return <p aria-busy="true">Loading tickets…</p>;
  if ("refusal" in listing) {
    return <GrievanceRefusalNotice refusal={listing.refusal} returnTo={PAGE_PATH} />;
  }
  if (listing.items.length === 0) return <p>No tickets match.</p>;
  return (
    <>
      <table>
        <caption>Tickets, oldest resolve date first</caption>
        <thead>
          <tr>
            <th scope="col">Ticket</th>
            <th scope="col">About</th>
            <th scope="col">Status</th>
            <th scope="col">Due</th>
            <th scope="col">Taken by</th>
          </tr>
        </thead>
        <tbody>
          {listing.items.map((item) => (
            <tr key={item.id}>
              <th scope="row">
                <Link href={`${PAGE_PATH}/${item.id}`}>{item.ticketNumber}</Link>
              </th>
              <td>{labelOf(GRIEVANCE_CATEGORY_LABELS, item.category)}</td>
              <td>{labelOf(GRIEVANCE_STATUS_LABELS, item.status)}</td>
              <td>
                <Due item={item} />
              </td>
              <td>
                {item.assignedTo === null
                  ? "No one"
                  : item.assignedTo === myId
                    ? "You"
                    : "Another staff member"}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {listing.moreRefusal !== undefined && (
        <GrievanceRefusalNotice refusal={listing.moreRefusal} returnTo={PAGE_PATH} />
      )}
      {listing.nextCursor !== null && (
        <button
          type="button"
          disabled={isLoadingMore}
          onClick={() => onMore(listing.items, listing.nextCursor as string)}
        >
          {isLoadingMore ? "Loading…" : "Show more"}
        </button>
      )}
    </>
  );
}
