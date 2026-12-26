"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { dateText, indiaDate } from "@/lib/hours-text";
import type { Locale } from "@/lib/i18n";
import { displayPhone } from "@/lib/phone";
import {
  answerShopReport,
  readShopReports,
  type ShopAnswer,
  type ShopReport,
} from "@/lib/shop-reports-api";
import { branchHoursPath, branchPath, offerEditPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { profilePath } from "../ProviderShell";
import { useCallGuard } from "../use-call-guard";
import { useBusiness } from "../useProviderBusiness";

// SCR-WP-16, the part R0 needs (ST-071 design §6, DEC-093): what customers say is wrong, first in
// the overview's attention list, with the way to change it and the two answers. A hook reads them,
// as the list counts them (ST-111's rental checks do the same).

export type ShopReports = {
  reports: ShopReport[];
  isSending: boolean;
  /** What the last answer did, once for the whole list. */
  said: ProviderCopyKey | null;
  answer: (report: ShopReport, answer: ShopAnswer) => Promise<void>;
};

/** Until they are read, or when they can't be, nothing is said of them. */
export function useShopReports(businessId: string): ShopReports {
  const guardOf = useCallGuard();
  const guard = useRef(guardOf);
  guard.current = guardOf; // a new function each render, so it is no dependency of the read
  const [read, setRead] = useState<{ businessId: string; reports: ShopReport[] }>();
  const [isSending, setSending] = useState(false);
  const [said, setSaid] = useState<ProviderCopyKey | null>(null);
  const [reads, setReads] = useState(0);
  useEffect(() => {
    let isCurrent = true;
    void readShopReports(businessId, guard.current()).then((outcome) => {
      if (isCurrent && outcome.status === "found") setRead({ businessId, reports: outcome.value });
    });
    return () => {
      isCurrent = false;
    };
  }, [businessId, reads]);
  const answer = async (report: ShopReport, given: ShopAnswer) => {
    setSending(true);
    setSaid(null);
    const outcome = await answerShopReport(report, given, guardOf());
    setSending(false);
    setSaid(saidOf(outcome.status));
    // Answered, or settled by someone else since: the list tells which are left.
    if (!isUnsent(outcome.status)) setReads((count) => count + 1);
  };
  return {
    reports: read?.businessId === businessId ? read.reports : [],
    isSending,
    said,
    answer,
  };
}

/** No answer came, so the same press can be made again; anything else is a word on this report. */
const isUnsent = (status: string) =>
  ["offline", "unavailable", "rate-limited", "signed-out"].includes(status);

function saidOf(status: string): ProviderCopyKey {
  if (status === "found") return "wp.report.sent";
  return isUnsent(status) ? "wp.report.failed" : "wp.report.settled";
}

type RowsProps = {
  shop: ShopReports;
  branchNameOf: (branchId: string) => string;
  /** Takes the focus when a row goes. */
  onAnswered: () => void;
};

export function ShopReportRows({ shop, branchNameOf, onAnswered }: RowsProps) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const [now] = useState(() => Date.now());
  const answer = async (report: ShopReport, given: ShopAnswer) => {
    await shop.answer(report, given);
    onAnswered();
  };
  return shop.reports.map((report) => (
    <li key={report.id} className="shop-report">
      <p id={`report-${report.id}`}>
        <strong>{tp(locale, `wp.report.said.${report.reason}`, { count: report.people })}</strong>
        <br />
        <span className="muted">
          <bdi>{whereOf(locale, report, branchNameOf(report.branchId), now)}</bdi>
        </span>
      </p>
      {report.currentPhone !== null && (
        <p className="shop-report-now">
          {tp(locale, "wp.report.now")} <strong>{displayPhone(report.currentPhone)}</strong>
        </p>
      )}
      <Link
        href={fixPathOf(business.id, report)}
        className="action primary"
        aria-describedby={`report-${report.id}`}
      >
        {tp(locale, `wp.report.fix.${report.reason}`)}
      </Link>
      <div className="rental-answers">
        <button
          type="button"
          disabled={shop.isSending}
          aria-describedby={`report-${report.id}`}
          onClick={() => void answer(report, "FIXED")}
        >
          {tp(locale, "wp.report.fixed")}
        </button>
        <button
          type="button"
          disabled={shop.isSending}
          aria-describedby={`report-${report.id}`}
          onClick={() => void answer(report, "RIGHT")}
        >
          {tp(locale, rightOf(report))}
        </button>
      </div>
      <p className="muted">
        {Date.parse(report.answerBy) > now
          ? tp(locale, "wp.report.by", {
              date: dateText(locale, indiaDate(new Date(report.answerBy)).date),
            })
          : tp(locale, "wp.report.late")}
      </p>
    </li>
  ));
}

/** Said once for the whole list, and drawn: an answer takes its own row away. */
export function ShopReportsSaid({ shop }: { shop: ShopReports }) {
  const { locale } = useProviderLocale();
  return <p role="status">{shop.said !== null && tp(locale, shop.said)}</p>;
}

/** "Jayanagar · 2 people · Today": where, how many, and the last day that anyone said so. */
function whereOf(locale: Locale, report: ShopReport, branchName: string, now: number): string {
  const place = report.offer === null ? branchName : `${report.offer.title}, ${branchName}`;
  return tp(locale, "wp.report.where", {
    place,
    count: report.people,
    day:
      report.lastReportedOn === indiaDate(new Date(now)).date
        ? tp(locale, "wp.report.today")
        : dateText(locale, report.lastReportedOn),
  });
}

/** "It is right" would be read the wrong way round where a customer says that something isn't. */
function rightOf({ reason }: ShopReport): ProviderCopyKey {
  return reason === "PERMANENTLY_CLOSED" || reason === "WRONG_STOCK"
    ? `wp.report.right.${reason}`
    : "wp.report.right";
}

/** Where the owner changes it. */
function fixPathOf(businessId: string, { reason, branchId, offer }: ShopReport): string {
  if (offer !== null) return offerEditPath(businessId, branchId, offer.id);
  switch (reason) {
    case "WRONG_HOURS":
      return branchHoursPath(businessId, branchId);
    case "PERMANENTLY_CLOSED":
      return `${profilePath(businessId)}#operational-status`;
    case "WRONG_LOCATION":
      return `${branchPath(businessId, branchId)}#branch-location`;
    case "WRONG_COVERAGE":
      return `${branchPath(businessId, branchId)}#branch-area`;
    default:
      return `${branchPath(businessId, branchId)}#branch-contacts`;
  }
}
