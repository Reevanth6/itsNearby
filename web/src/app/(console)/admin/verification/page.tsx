"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { SlaState } from "@/components/admin/SlaState";
import {
  CASE_STATUS_LABELS,
  CLAIM_TYPE_LABELS,
  QUEUE_LABELS,
  SLA_LABELS,
  labelOf,
} from "@/components/admin/verification/labels";
import { RefusalNotice } from "@/components/admin/verification/RefusalNotice";
import { restoreSession, useSession } from "@/lib/auth";
import { signInHref } from "@/lib/returnTo";
import {
  listCases,
  readSummary,
  type CaseFilter,
  type CaseSummary,
  type Outcome,
  type QueueSummary,
  type Refusal,
} from "@/lib/verification-api";

// SCR-AD-01/02 (AD-01, AD-02; ST-052 slice 3): open cases per queue and SLA state, then the cases,
// oldest due first. Client-rendered; the API enforces the staff roles and the staff factor.

const PAGE_PATH = "/admin/verification";
const DUE = new Intl.DateTimeFormat("en-IN", {
  timeZone: "Asia/Kolkata",
  dateStyle: "medium",
  timeStyle: "short",
});

const ASSIGNEE_CHOICES: ReadonlyArray<readonly [CaseFilter["assignee"], string]> = [
  ["", "Anyone or no one"],
  ["me", "Mine"],
  ["none", "Not taken"],
];

type Listing =
  | { items: CaseSummary[]; nextCursor: string | null; moreRefusal?: Refusal }
  | { refusal: Refusal }
  | null;

export default function VerificationQueuePage() {
  const session = useSession();
  const [filter, setFilter] = useState<CaseFilter>({ queue: "", assignee: "" });
  const [summary, setSummary] = useState<Outcome<QueueSummary> | null>(null);
  const [listing, setListing] = useState<Listing>(null);
  const [isLoadingMore, setIsLoadingMore] = useState(false);
  // Which listing a "Show more" answer belongs to: ending a listing (a new filter, or leaving the
  // page) moves it on, so a late page of the old filter can't replace the new list (CS-40).
  const listingGeneration = useRef(0);

  useEffect(() => {
    void restoreSession();
  }, []);

  useEffect(() => {
    if (session.status !== "signed-in") return;
    let isCurrent = true;
    void readSummary().then((next) => {
      if (isCurrent) setSummary(next);
    });
    return () => {
      isCurrent = false;
    };
  }, [session.status]);

  useEffect(() => {
    if (session.status !== "signed-in") return;
    let isCurrent = true;
    setListing(null);
    setIsLoadingMore(false);
    void listCases(filter, null).then((next) => {
      if (isCurrent) setListing(next.status === "done" ? next.value : { refusal: next.refusal });
    });
    return () => {
      isCurrent = false;
      listingGeneration.current += 1;
    };
  }, [session.status, filter]);

  async function loadMore(items: CaseSummary[], cursor: string) {
    const generation = listingGeneration.current;
    setIsLoadingMore(true);
    const next = await listCases(filter, cursor);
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
        <h1>Verification queue</h1>
        <p>
          <Link href={signInHref("en", PAGE_PATH)}>Sign in</Link> to review claims.
        </p>
      </main>
    );
  }

  return (
    <main>
      <h1>Verification queue</h1>
      <SummaryTable summary={summary} />
      <form className="case-filters" onSubmit={(event) => event.preventDefault()}>
        <label>
          Queue
          <select
            value={filter.queue}
            onChange={(event) => setFilter({ ...filter, queue: event.target.value })}
          >
            <option value="">All queues</option>
            {Object.entries(QUEUE_LABELS).map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </select>
        </label>
        <label>
          Taken by
          <select
            value={filter.assignee}
            onChange={(event) =>
              setFilter({ ...filter, assignee: event.target.value as CaseFilter["assignee"] })
            }
          >
            {ASSIGNEE_CHOICES.map(([choice, label]) => (
              <option key={choice} value={choice}>
                {label}
              </option>
            ))}
          </select>
        </label>
      </form>
      <CaseList listing={listing} isLoadingMore={isLoadingMore} onMore={loadMore} />
    </main>
  );
}

function SummaryTable({ summary }: { summary: Outcome<QueueSummary> | null }) {
  if (summary === null) return <p aria-busy="true">Counting open cases…</p>;
  if (summary.status === "refused")
    return <RefusalNotice refusal={summary.refusal} returnTo={PAGE_PATH} />;
  if (summary.value.queues.length === 0) return <p>No open cases.</p>;
  const { queues } = summary.value;
  const totals = [
    { label: "On track", state: "ON_TRACK", count: sumOf(queues.map((queue) => queue.onTrack)) },
    { label: "Due soon", state: "DUE_SOON", count: sumOf(queues.map((queue) => queue.dueSoon)) },
    { label: "Overdue", state: "BREACHED", count: sumOf(queues.map((queue) => queue.breached)) },
    { label: "Not taken", state: null, count: sumOf(queues.map((queue) => queue.unassigned)) },
  ];
  return (
    <>
      <dl className="totals" aria-label="Open cases in all queues">
        {totals.map(({ label, state, count }) => (
          // A colour only where there is something to see to.
          <div key={label} className={count > 0 && state !== null ? state : undefined}>
            <dt>{label}</dt>
            <dd>{count}</dd>
          </div>
        ))}
      </dl>
      <table>
        <caption>Open cases</caption>
        <thead>
          <tr>
            <th scope="col">Queue</th>
            <th scope="col">On track</th>
            <th scope="col">Due soon</th>
            <th scope="col">Overdue</th>
            <th scope="col">Not taken</th>
          </tr>
        </thead>
        <tbody>
          {summary.value.queues.map((count) => (
            <tr key={count.queue}>
              <th scope="row">{labelOf(QUEUE_LABELS, count.queue)}</th>
              <td>{count.onTrack}</td>
              <td>{count.dueSoon}</td>
              <td>{count.breached}</td>
              <td>{count.unassigned}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

const sumOf = (counts: number[]) => counts.reduce((total, count) => total + count, 0);

type CaseListProps = {
  listing: Listing;
  isLoadingMore: boolean;
  onMore: (items: CaseSummary[], cursor: string) => void;
};

function CaseList({ listing, isLoadingMore, onMore }: CaseListProps) {
  if (listing === null) return <p aria-busy="true">Loading cases…</p>;
  if ("refusal" in listing) return <RefusalNotice refusal={listing.refusal} returnTo={PAGE_PATH} />;
  if (listing.items.length === 0) return <p>No cases match.</p>;
  return (
    <>
      <table>
        <caption>Cases, oldest due first</caption>
        <thead>
          <tr>
            <th scope="col">Business</th>
            <th scope="col">Claim</th>
            <th scope="col">Queue</th>
            <th scope="col">Status</th>
            <th scope="col">Due</th>
            <th scope="col">Taken by</th>
            <th scope="col">Evidence</th>
          </tr>
        </thead>
        <tbody>
          {listing.items.map((item) => (
            <tr key={item.caseId}>
              <th scope="row">
                <Link href={`${PAGE_PATH}/${item.caseId}`}>{item.businessName}</Link>
                {item.hasConflict ? " (rival claims)" : ""}
              </th>
              <td>{labelOf(CLAIM_TYPE_LABELS, item.claimType)}</td>
              <td>{labelOf(QUEUE_LABELS, item.queue)}</td>
              <td>{labelOf(CASE_STATUS_LABELS, item.status)}</td>
              <td>
                {DUE.format(new Date(item.slaDueAt))}{" "}
                <SlaState state={item.slaState} label={labelOf(SLA_LABELS, item.slaState)} />
              </td>
              <td>
                {item.assignee === null
                  ? "No one"
                  : item.assignee.isMe
                    ? "You"
                    : "Another reviewer"}
              </td>
              <td>{item.evidenceCount}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {listing.moreRefusal !== undefined && (
        <RefusalNotice refusal={listing.moreRefusal} returnTo={PAGE_PATH} />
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
