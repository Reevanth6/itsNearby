"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useId, type ReactNode } from "react";
import { PriceLine } from "@/components/PriceLine";
import { readSchedule } from "@/lib/branch-hours-api";
import { tpAs } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import { offerPriceText } from "@/lib/offer-price";
import { NO_FILTER, type ProviderOffer } from "@/lib/offers-api";
import type { BranchSummary } from "@/lib/provider-api";
import { stockTone } from "@/lib/result-text";
import { branchName } from "../attention";
import { StatusPanel } from "../branch/hours/StatusPanel";
import { useKeyedRead } from "../branch/hours/useKeyedRead";
import { useBusinessWords } from "../business-words";
import { canOpenBranch, catalogRightsOf } from "../catalog/catalog-access";
import { offerNameOf, priceInputOf, statusWords, stockWords } from "../catalog/catalog-text";
import { readRefusalOf, useOfferList } from "../catalog/useOfferList";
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
  const titleId = useId();
  const reads = useKeyedRead(summary.id, readSchedule);
  const { read } = reads;
  return (
    <section aria-labelledby={titleId}>
      <h2 id={titleId}>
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
  const { kind } = useBusinessWords();
  const pathname = usePathname();
  const titleId = useId();
  const list = useOfferList(summary.id, NO_FILTER);
  const { read } = list;
  const offers = read?.status === "found" ? read.offers : [];
  const canAdd = catalogRightsOf(business, summary.status).canWrite;
  return (
    <section aria-labelledby={titleId}>
      <div className="section-head">
        <h2 id={titleId}>{tpAs(locale, kind, "wp.catalog.title")}</h2>
        {canAdd && (
          <Link className="action primary" href={newOfferPath(business.id, summary.id)}>
            {tpAs(locale, kind, "wp.catalog.add")}
          </Link>
        )}
      </div>
      {read === null && <LoadingState onRetry={list.reload} />}
      {read !== null && read.status !== "found" && (
        <ProviderRefusalNotice
          refusal={readRefusalOf(read)}
          returnTo={pathname}
          onRetry={list.reload}
        />
      )}
      {read?.status === "found" && offers.length === 0 && (
        <p>{tpAs(locale, kind, "wp.catalog.empty")}</p>
      )}
      {offers.length > 0 && (
        <ul className="today-offers">
          {offers.slice(0, OFFERS_SHOWN).map((offer) => (
            <TodayOffer key={offer.id} offer={offer} />
          ))}
        </ul>
      )}
      <p>
        <Link href={catalogPath(business.id, summary.id)}>
          {tpAs(locale, kind, "wp.today.allOffers")}
        </Link>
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
