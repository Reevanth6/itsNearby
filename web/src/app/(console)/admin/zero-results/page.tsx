"use client";

import Link from "next/link";
import { useEffect, useState, type FormEvent } from "react";
import {
  readZeroResultReport,
  type DayRange,
  type ReportOutcome,
  type ZeroResultQuery,
  type ZeroResultReport,
} from "@/lib/admin-api";
import { restoreSession, useSession, type Session } from "@/lib/auth";
import { signInHref } from "@/lib/returnTo";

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

export default function ZeroResultsPage() {
  const session = useSession();
  const [range, setRange] = useState<DayRange>({ from: "", to: "" });
  const [asked, setAsked] = useState<DayRange>(range);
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
    setAsked({ ...range });
  }

  return (
    <main>
      <h1>Searches that found nothing</h1>
      <p className="muted">
        Counted without who searched, by day, query and nearest locality. Long numbers in queries
        show as #.
      </p>
      <form className="report-range" onSubmit={show}>
        <label>
          From
          <input
            type="date"
            value={range.from}
            onChange={(event) => setRange({ ...range, from: event.target.value })}
          />
        </label>
        <label>
          To
          <input
            type="date"
            value={range.to}
            onChange={(event) => setRange({ ...range, to: event.target.value })}
          />
        </label>
        <button type="submit">Show</button>
      </form>
      <ReportView sessionStatus={session.status} outcome={outcome} />
    </main>
  );
}

type ReportViewProps = { sessionStatus: Session["status"]; outcome: ReportOutcome | null };

function ReportView({ sessionStatus, outcome }: ReportViewProps) {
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
      return <ReportTable report={outcome.report} />;
    case "forbidden":
      return <p className="error">Only moderators and platform admins can see this report.</p>;
    case "consent-required":
      return (
        <p className="error">
          Your account must accept the current terms first.{" "}
          <Link href={SIGN_IN}>Sign in again</Link> to accept them.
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

function ReportTable({ report }: { report: ZeroResultReport }) {
  const days = `${report.from} to ${report.to} (Indian days)`;
  if (report.items.length === 0) return <p>No search came up empty from {days}.</p>;
  return (
    <table className="report">
      <caption>Most searched first, {days}</caption>
      <thead>
        <tr>
          <th scope="col">Query</th>
          <th scope="col">Locality</th>
          <th scope="col">Searches</th>
          <th scope="col">Last searched</th>
        </tr>
      </thead>
      <tbody>
        {report.items.map((item) => (
          <tr key={`${item.normalizedQuery} ${item.localityId}`}>
            <td>{item.normalizedQuery}</td>
            <td>{localityOf(item)}</td>
            <td>{item.searchCount}</td>
            <td>{LAST_SEARCHED.format(new Date(item.lastSearchedAt))}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

/** No locality within reach of the search, or one the gazetteer no longer has. */
function localityOf(item: ZeroResultQuery): string {
  if (item.localityName !== null) return item.localityName;
  return item.localityId === null ? "None nearby" : "No longer listed";
}
