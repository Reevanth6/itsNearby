"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { when } from "@/components/admin/branches/format";
import { labelOf, RETRY_LABELS } from "@/components/admin/enforcement/labels";
import { StaffFrame } from "@/components/admin/enforcement/StaffFrame";
import { DueMark } from "@/components/admin/reports/DueMark";
import {
  OUTCOME_LABELS,
  REASON_LABELS,
  REPORT_REFUSALS,
  reportPath,
  REPORTS_PATH,
  VIEW_LABELS,
  whyText,
} from "@/components/admin/reports/labels";
import { StaffRefusalNotice } from "@/components/admin/StaffRefusalNotice";
import { restoreSession, useSession } from "@/lib/auth";
import {
  countReports,
  listReports,
  REPORT_VIEWS,
  type ReportCounts,
  type ReportOutcome,
  type ReportPage,
  type ReportSummary,
  type ReportView,
} from "@/lib/report-admin-api";

// AD-06, the part R0 needs (ST-071 design §6, DEC-093): the report cases, those that need staff
// first. The API leaves out what a staff member has a part in.

type Listing = { view: ReportView; reads: number; outcome: ReportOutcome<ReportPage> };

export default function ReportsPage() {
  const session = useSession();
  const userId = session.user?.id ?? null;
  const [view, setView] = useState<ReportView>("STAFF");
  const [reads, setReads] = useState(0);
  const [listing, setListing] = useState<Listing | null>(null);
  const [counts, setCounts] = useState<ReportCounts | null>(null);
  const [more, setMore] = useState<"idle" | "loading" | "failed">("idle");
  // A late "Show more" of a view left since can't add its rows to the new one (CS-40).
  const generation = useRef(0);

  useEffect(() => {
    void restoreSession();
  }, []);

  useEffect(() => {
    if (userId === null) return;
    let isCurrent = true;
    generation.current += 1;
    setMore("idle");
    void listReports(view, null).then((outcome) => {
      if (isCurrent) setListing({ view, reads, outcome });
    });
    void countReports().then((outcome) => {
      if (isCurrent && outcome.status === "done") setCounts(outcome.value);
    });
    return () => {
      isCurrent = false;
    };
  }, [userId, view, reads]);

  async function showMore(page: ReportPage, cursor: string) {
    const mine = generation.current;
    setMore("loading");
    const next = await listReports(view, cursor);
    if (mine !== generation.current) return;
    if (next.status === "refused") return setMore("failed");
    setMore("idle");
    const items = [...page.items, ...next.value.items];
    setListing({ view, reads, outcome: { status: "done", value: { ...next.value, items } } });
  }

  const shown = listing?.view === view && listing.reads === reads ? listing.outcome : null;
  return (
    <StaffFrame
      session={session}
      title="Reports"
      guest="to see the reports."
      pagePath={REPORTS_PATH}
    >
      <h1>Reports</h1>
      <p className="muted">
        What people told us is wrong with a shop or an item. The shop is asked first, but for a
        possible fraud.
      </p>
      <div className="report-views" role="group" aria-label="Which reports">
        {REPORT_VIEWS.map((option) => (
          <button
            key={option}
            type="button"
            aria-pressed={option === view}
            onClick={() => setView(option)}
          >
            {VIEW_LABELS[option]}
            {countOf(option, counts)}
          </button>
        ))}
      </div>
      {shown === null && <p aria-busy="true">Loading reports…</p>}
      {shown?.status === "refused" && (
        <StaffRefusalNotice
          refusal={shown.refusal}
          returnTo={REPORTS_PATH}
          texts={REPORT_REFUSALS}
          retryLabels={RETRY_LABELS}
          onRetry={() => setReads((count) => count + 1)}
        />
      )}
      {shown?.status === "done" && (
        <Cases
          view={view}
          page={shown.value}
          more={more}
          onMore={(cursor) => void showMore(shown.value, cursor)}
        />
      )}
    </StaffFrame>
  );
}

/** " (3)" for what waits; closed ones aren't counted. */
function countOf(view: ReportView, counts: ReportCounts | null): string {
  if (counts === null || view === "CLOSED") return "";
  return ` (${view === "STAFF" ? counts.staff : counts.shop})`;
}

type CasesProps = {
  view: ReportView;
  page: ReportPage;
  more: "idle" | "loading" | "failed";
  onMore: (cursor: string) => void;
};

/** The columns of a view; on a phone each cell carries its column's name itself. */
function columnsOf(view: ReportView): string[] {
  return [
    "What is wrong",
    "Where",
    "People",
    view === "STAFF" ? "Why it is here" : "State",
    view === "CLOSED" ? "Closed" : "Look at it by",
  ];
}

function Cases({ view, page, more, onMore }: CasesProps) {
  if (page.items.length === 0)
    return <p>{view === "STAFF" ? "Nothing needs you now." : "No reports here."}</p>;
  const cursor = page.nextCursor;
  const columns = columnsOf(view);
  // Explicit roles: the narrow screens' CSS shows rows as cards, which drops a table's own.
  return (
    <>
      <table className="report-table" role="table">
        <caption>
          {view === "CLOSED" ? "Closed reports, newest first" : "Reports, earliest deadline first"}
        </caption>
        <thead role="rowgroup">
          <tr role="row">
            {columns.map((column) => (
              <th key={column} role="columnheader" scope="col">
                {column}
              </th>
            ))}
          </tr>
        </thead>
        <tbody role="rowgroup">
          {page.items.map((item) => (
            <Case key={item.id} item={item} columns={columns} />
          ))}
        </tbody>
      </table>
      {cursor !== null && (
        <p>
          <button type="button" disabled={more === "loading"} onClick={() => onMore(cursor)}>
            Show more
          </button>
        </p>
      )}
      {more === "failed" && <p role="alert">{REPORT_REFUSALS.unavailable}</p>}
    </>
  );
}

function Case({ item, columns }: { item: ReportSummary; columns: string[] }) {
  const [reason, place, people, state, time] = columns;
  return (
    <tr role="row">
      <td role="cell" data-label={reason}>
        <Link href={reportPath(item.id)}>{labelOf(REASON_LABELS, item.reason)}</Link>
      </td>
      <td role="cell" data-label={place}>
        <bdi>{item.businessName}</bdi>
        {item.offer !== null && (
          <>
            {": "}
            <bdi>{item.offer.title}</bdi>
          </>
        )}
        {item.localityName !== null && <span className="muted">{item.localityName}</span>}
      </td>
      <td role="cell" data-label={people}>
        {item.people}
      </td>
      <td role="cell" data-label={state}>
        {stateOf(item)}
      </td>
      <td role="cell" data-label={time}>
        {item.closedAt === null ? <DueMark report={item} /> : when(item.closedAt)}
      </td>
    </tr>
  );
}

function stateOf({ outcome, why, people, staffFrom }: ReportSummary): string {
  if (outcome !== null) return labelOf(OUTCOME_LABELS, outcome);
  if (why !== null) return whyText(why, people);
  return `The shop has until ${when(staffFrom)}`;
}
