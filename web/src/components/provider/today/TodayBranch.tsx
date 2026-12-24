"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import type { ReactNode } from "react";
import { PriceLine } from "@/components/PriceLine";
import { readSchedule } from "@/lib/branch-hours-api";
import { tp } from "@/lib/copy-provider";
import { offerPriceText } from "@/lib/offer-price";
import { NO_FILTER, type ProviderOffer } from "@/lib/offers-api";
import type { BranchSummary } from "@/lib/provider-api";
import { stockTone } from "@/lib/result-text";
import { branchName } from "../attention";
import { StatusPanel } from "../branch/hours/StatusPanel";
import { useKeyedRead } from "../branch/hours/useKeyedRead";
import { canOpenBranch, catalogRightsOf } from "../catalog/catalog-access";
import { offerNameOf, priceInputOf, statusWords, stockWords } from "../catalog/catalog-text";
import { useOfferList } from "../catalog/useOfferList";
import { catalogPath, newOfferPath, offerEditPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState } from "../ProviderParts";
import { ProviderRefusalNotice } from "../ProviderRefusalNotice";
import { useBusiness } from "../useProviderBusiness";

// The overview's daily work for one branch (ST-097a, SCR-MP-01, DEC-082): is it available, and what
// does it sell. The pages these come from keep everything else.

/** Enough to see the day's stock; the rest is a tap away. */
const OFFERS_SHOWN = 5;

type BranchProps = { summary: BranchSummary; children?: ReactNode };

/** `children` stands between the two: what needs attention. */
export function TodayBranch({ summary, children }: BranchProps) {
  const { business } = useBusiness();
  return (
    <>
      {/* S-77: a catalog editor may not read a branch's schedule, so has no status to set. */}
      {canOpenBranch(business) && <TodayStatus summary={summary} />}
      {children}
      <TodayOffers summary={summary} />
    </>
  );
}

function TodayStatus({ summary }: { summary: BranchSummary }) {
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  const reads = useKeyedRead(summary.id, readSchedule);
  const { read } = reads;
  return (
    <section aria-labelledby="today-status">
      <h2 id="today-status">
        {tp(locale, "wp.status.title")}: <bdi>{branchName(summary, locale)}</bdi>
      </h2>
      {read === null ? (
        <LoadingState onRetry={reads.reload} />
      ) : read.status !== "found" ? (
        <ProviderRefusalNotice refusal={read} returnTo={pathname} onRetry={reads.reload} />
      ) : (
        <StatusPanel schedule={read.value} summary={summary} reads={reads} />
      )}
    </section>
  );
}

function TodayOffers({ summary }: { summary: BranchSummary }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const list = useOfferList(summary.id, NO_FILTER);
  const offers = list.read?.status === "found" ? list.read.offers : [];
  const canAdd = catalogRightsOf(business, summary.status).canWrite;
  return (
    <section aria-labelledby="today-offers">
      <div className="section-head">
        <h2 id="today-offers">{tp(locale, "wp.catalog.title")}</h2>
        {canAdd && (
          <Link className="action primary" href={newOfferPath(business.id, summary.id)}>
            {tp(locale, "wp.catalog.add")}
          </Link>
        )}
      </div>
      {list.read === null && <LoadingState onRetry={list.reload} />}
      {list.read !== null && list.read.status !== "found" && (
        <p>
          {tp(locale, "wp.today.offersFailed")}{" "}
          <button type="button" onClick={list.reload}>
            {tp(locale, "wp.common.retry")}
          </button>
        </p>
      )}
      {list.read?.status === "found" && offers.length === 0 && (
        <p>{tp(locale, "wp.catalog.empty")}</p>
      )}
      {offers.length > 0 && (
        <ul className="today-offers">
          {offers.slice(0, OFFERS_SHOWN).map((offer) => (
            <TodayOffer key={offer.id} offer={offer} />
          ))}
        </ul>
      )}
      <p>
        <Link href={catalogPath(business.id, summary.id)}>{tp(locale, "wp.today.allOffers")}</Link>
      </p>
    </section>
  );
}

function TodayOffer({ offer }: { offer: ProviderOffer }) {
  const { locale } = useProviderLocale();
  const name = offerNameOf(offer, locale);
  const { stock } = offer;
  return (
    <li>
      <div>
        <Link href={offerEditPath(offer.businessId, offer.branchId, offer.id)}>
          <bdi lang={name.lang}>{name.text}</bdi>
        </Link>
        <p className="muted">
          <PriceLine parts={offerPriceText(locale, priceInputOf(offer, locale)).parts} />
          {" · "}
          {statusWords(locale, offer.status)}
        </p>
      </div>
      {stock !== null && (
        <span className={`state ${stockTone(stock)}`}>{stockWords(locale, stock.status)}</span>
      )}
    </li>
  );
}
