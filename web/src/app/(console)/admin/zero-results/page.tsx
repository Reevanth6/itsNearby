"use client";

import Link from "next/link";
import { useEffect, useState, type FormEvent } from "react";
import {
  readZeroResultReport,
  type FilteredChoice,
  type ReportOutcome,
  type ReportRequest,
  type ZeroResultQuery,
  type ZeroResultReport,
} from "@/lib/admin-api";
import { restoreSession, useSession, type Session } from "@/lib/auth";
import { signInHref } from "@/lib/returnTo";
import { authenticatorHref } from "@/lib/staff-factor";

// DEC-020 part 4 (ST-033): the searches that found nothing, for moderators and platform admins, so
// the catalog and synonyms can fill the gaps. Client-rendered; the API enforces the roles.
// TODO(R0, ST-053): console copy through t() (English-first in R0, as the rest of the console).

const PAGE_PATH = "/admin/zero-results";
const SIGN_IN = signInHref("en", PAGE_PATH);
const LAST_SEARCHED = new Intl.DateTimeFormat("en-IN", {
  timeZone: "Asia/Kolkata",
  dateStyle: "medium",
  timeStyle: "short",
});

/** What each filter name the API stores means (DEC-020 item 7); values are never kept. */
const FILTER_LABELS: Readonly<Record<string, string>> = {
  RADIUS: "Within a radius",
  NO_AUTO_EXPAND: "Not widened",
  CATEGORY: "Category",
  RESULT_KINDS: "Result kinds",
  PRICE_TYPES: "Price types",
  MIN_PRICE: "Min price",
  MAX_PRICE: "Max price",
  MIN_RATING: "Min rating",
  IN_STOCK: "In stock",
  VERIFIED: "Verified only",
};

const FILTERED_CHOICES: ReadonlyArray<readonly [FilteredChoice, string]> = [
  ["all", "All"],
  ["with", "Only with filters"],
  ["without", "Only without filters"],
];

/** Which searches a report lists: its caption, and the sentence shown when it has no rows. */
type ListedSearches = { caption: string; emptyReportText: string };

const LISTED: Readonly<Record<FilteredChoice, ListedSearches>> = {
  all: { caption: "Most searched first", emptyReportText: "No search came up empty" },
  with: {
    caption: "Searches with filters, most searched first",
    emptyReportText: "No search with filters came up empty",
  },
  without: {
    caption: "Searches without filters, most searched first",
    emptyReportText: "No search without filters came up empty",
  },
};

export default function ZeroResultsPage() {
  const session = useSession();
  const [request, setRequest] = useState<ReportRequest>({ from: "", to: "", filtered: "all" });
  const [asked, setAsked] = useState<ReportRequest>(request);
  const [outcome, setOutcome] = useState<ReportOutcome | null>(null);

  useEffect(() => {
    void restoreSession();
  }, []);

  useEffect(() => {
    if (session.status !== "signed-in") return;
    let isCurrent = true;
    void readZeroResultReport(asked).then((next) => {
      if (isCurrent) setOutcome(next);
    });
    return () => {
      isCurrent = false;
    };
  }, [session.status, asked]);

  function show(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setOutcome(null);
    setAsked({ ...request });
  }

  return (
    <main>
      <h1>Searches that found nothing</h1>
      <p className="muted">
        Counted without who searched, by day, query, nearest locality and the filters used (not
        their values). Long numbers in queries show as #. A search narrowed by filters may find
        something without them: the gap is in that kind of provider. A locality shows only for 10 or
        more searches over a range of at least 7 days.
      </p>
      <form className="report-range" onSubmit={show}>
        <label>
          From
          <input
            type="date"
            value={request.from}
            onChange={(event) => setRequest({ ...request, from: event.target.value })}
          />
        </label>
        <label>
          To
          <input
            type="date"
            value={request.to}
            onChange={(event) => setRequest({ ...request, to: event.target.value })}
          />
        </label>
        <label>
          Searches
          <select
            value={request.filtered}
            onChange={(event) =>
              setRequest({ ...request, filtered: event.target.value as FilteredChoice })
            }
          >
            {FILTERED_CHOICES.map(([choice, label]) => (
              <option key={choice} value={choice}>
                {label}
              </option>
            ))}
          </select>
        </label>
        <button type="submit">Show</button>
      </form>
      <ReportView sessionStatus={session.status} outcome={outcome} filtered={asked.filtered} />
    </main>
  );
}

type ReportViewProps = {
  sessionStatus: Session["status"];
  outcome: ReportOutcome | null;
  filtered: FilteredChoice;
};

function ReportView({ sessionStatus, outcome, filtered }: ReportViewProps) {
  if (sessionStatus === "unknown") return <p className="muted">Loading…</p>;
  if (sessionStatus === "guest" || outcome?.status === "signed-out")
    return (
      <p>
        <Link href={SIGN_IN}>Sign in</Link> with a moderator or platform admin account to see this
        report.
      </p>
    );
  if (outcome === null) return <p className="muted">Loading…</p>;
  switch (outcome.status) {
    case "found":
      return <ReportTable report={outcome.report} listed={LISTED[filtered]} />;
    case "forbidden":
      return <p className="error">Only moderators and platform admins can see this report.</p>;
    case "consent-required":
      return (
        <p className="error">
          Your account must accept the current terms first.{" "}
          <Link href={SIGN_IN}>Sign in again</Link> to accept them.
        </p>
      );
    case "factor-required":
      return (
        <p>
          <Link href={authenticatorHref(PAGE_PATH)}>
            Enter the code from your authenticator app
          </Link>{" "}
          to see this report. Staff confirm it&apos;s them on each sign-in and after 30 minutes
          away.
        </p>
      );
    case "invalid":
      return (
        <p className="error">
          Check the dates: the start can&apos;t be after the end, and the range is at most 90 days.
        </p>
      );
    default:
      return <p className="error">We couldn&apos;t load the report. Try again.</p>;
  }
}

type ReportTableProps = { report: ZeroResultReport; listed: ListedSearches };

function ReportTable({ report, listed }: ReportTableProps) {
  const days = `${report.from} to ${report.to} (Indian days)`;
  if (report.items.length === 0)
    return (
      <p>
        {listed.emptyReportText} from {days}.
      </p>
    );
  return (
    <table className="report">
      <caption>
        {listed.caption}, {days}
      </caption>
      <thead>
        <tr>
          <th scope="col">Query</th>
          <th scope="col">Locality</th>
          <th scope="col">Filters</th>
          <th scope="col">Searches</th>
          <th scope="col">Last searched</th>
        </tr>
      </thead>
      <tbody>
        {report.items.map((item) => (
          <tr
            key={[
              item.normalizedQuery,
              item.localityId,
              item.localityHidden,
              item.filters.join(","),
            ].join(" ")}
          >
            <td>{item.normalizedQuery}</td>
            <td>{localityOf(item)}</td>
            <td>{filtersOf(item)}</td>
            <td>{item.searchCount}</td>
            <td>{LAST_SEARCHED.format(new Date(item.lastSearchedAt))}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

/** A name this page doesn't know yet (a newer API) is shown as sent. */
function filtersOf(item: ZeroResultQuery): string {
  if (item.filters.length === 0) return "None";
  return item.filters.map((name) => FILTER_LABELS[name] ?? name).join(", ");
}

/**
 * Hidden by the API (too few searches, or a range under 7 days), no locality within reach of the
 * search, or one the gazetteer no longer has.
 */
function localityOf(item: ZeroResultQuery): string {
  if (item.localityHidden) return "Hidden (too few searches)";
  if (item.localityName !== null) return item.localityName;
  return item.localityId === null ? "None nearby" : "No longer listed";
}
