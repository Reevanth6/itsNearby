"use client";

import { useId, useState } from "react";
import { IsolatedList, PriceLine } from "@/components/PriceLine";
import { tp } from "@/lib/copy-provider";
import { t } from "@/lib/i18n";
import { offerPriceText } from "@/lib/offer-price";
import {
  EXPIRED,
  PRODUCT,
  STOCK_STATUSES,
  SUSPENDED,
  type OfferStamp,
  type ProviderOffer,
} from "@/lib/offers-api";
import {
  cardActionsOf,
  type CardActions,
  type CatalogRights,
  type CategoryUse,
} from "./catalog-access";
import { freshnessWords, offerNameOf, priceInputOf, statusWords, stockWords } from "./catalog-text";
import { NoticeLine } from "./OfferNotice";
import { Titled } from "./Titled";
import type { CategoryLookup } from "./useCategoryNames";
import { nameIdOf, titleIdOf, type OfferActions } from "./useOfferActions";
import { useProviderLocale } from "../ProviderLocale";

// One offer in the catalog list (ST-053 slice e1; design §38.2 item 4, §38.10; UX E-UX4, E-UX5,
// E-UX14; security S-76, S-84): its title, brand and model each in its own <bdi>, the price as
// customers read it, each value's freshness beside it, the status, and only the actions the
// person and the offer allow. Its refusals are said in it (OfferNotice).

/** 01 §3.3: "Not sure" is what an unset stock reads as, never a status to save (UX review 12). */
const UNKNOWN = "UNKNOWN";
const STOCK_CHOICES = STOCK_STATUSES.filter((value) => value !== UNKNOWN);

type Props = {
  offer: ProviderOffer;
  rights: CatalogRights;
  categoryName: CategoryLookup;
  actions: OfferActions;
  now: number;
  onDelete: (offer: ProviderOffer) => void;
};

function categoryUseOf(categoryName: CategoryLookup, categoryId: string): CategoryUse {
  const facts = categoryName(categoryId);
  if (facts === null || facts.status === "unavailable") return "unknown";
  return facts.status === "found" && facts.takesOffers ? "open" : "closed";
}

export function OfferRow({ offer, rights, categoryName, actions, now, onDelete }: Props) {
  const { locale } = useProviderLocale();
  const name = offerNameOf(offer, locale);
  const use = categoryUseOf(categoryName, offer.categoryId);
  const allowed = cardActionsOf(offer, rights, use);
  const label = (key: Parameters<typeof tp>[1]) => tp(locale, key);
  return (
    <tr role="row">
      <th role="rowheader" scope="row" id={titleIdOf(offer.id)} tabIndex={-1}>
        <bdi id={nameIdOf(offer.id)} lang={name.lang}>
          {name.text}
        </bdi>
        <ItemFacts offer={offer} categoryName={categoryName} />
      </th>
      <td role="cell" data-label={label("wp.catalog.price")}>
        <PriceCell offer={offer} now={now} />
        {allowed.confirmPrice && (
          <ActionButton actions={actions} offer={offer} part="price">
            {label("wp.catalog.priceStillCorrect")}
          </ActionButton>
        )}
      </td>
      <td role="cell" data-label={label("wp.catalog.column.stock")}>
        {/* A new version starts the select again from the stock it now has. */}
        <StockCell
          key={offer.version}
          offer={offer}
          now={now}
          allowed={allowed}
          actions={actions}
        />
      </td>
      <td role="cell" data-label={label("wp.catalog.filter.status")}>
        <p>{statusWords(locale, offer.status)}</p>
        <StatusReason offer={offer} use={use} allowed={allowed} />
        <MoreActions offer={offer} allowed={allowed} actions={actions} onDelete={onDelete} />
        <NoticeLine offer={offer} shown={actions.noticeFor(offer)} sending={actions.sending} />
      </td>
    </tr>
  );
}

/** Brand and model, then the kind and the category, each provider text isolated (S-84). */
function ItemFacts({ offer, categoryName }: Pick<Props, "offer" | "categoryName">) {
  const { locale } = useProviderLocale();
  const identity = [offer.brand, offer.model].filter((text) => text !== null && text !== "");
  const facts = categoryName(offer.categoryId);
  const kind = tp(
    locale,
    offer.kind === PRODUCT ? "wp.catalog.kind.PRODUCT" : "wp.catalog.kind.SERVICE",
  );
  const category =
    facts?.status === "found"
      ? facts.name
      : facts?.status === "gone"
        ? tp(locale, "wp.catalog.category.gone")
        : null;
  return (
    <>
      {identity.length > 0 && (
        <span className="catalog-line">
          <IsolatedList texts={identity.map(String)} separator=" · " />
        </span>
      )}
      <span className="catalog-line muted">
        {kind}
        {category !== null && (
          <>
            {" · "}
            <bdi>{category}</bdi>
          </>
        )}
      </span>
    </>
  );
}

type FreshnessProps = {
  stamp: OfferStamp;
  validUntil: string | null;
  now: number;
  /** Stock's own words once stale: customers see "Stock not recently confirmed" instead. */
  isStock?: boolean;
};

function Freshness({ stamp, validUntil, now, isStock = false }: FreshnessProps) {
  const { locale } = useProviderLocale();
  const words = freshnessWords(locale, stamp, validUntil, now);
  const text =
    isStock && stamp.freshness === "STALE"
      ? tp(locale, "wp.catalog.fresh.STALE_STOCK", { label: t(locale, "card.stockStale") })
      : words.text;
  // Only a fresh value is quiet; one to check stands out, in words as well (E-UX4).
  const tone = stamp.freshness === "FRESH" ? "catalog-line muted" : "catalog-line";
  return (
    <span className={tone}>
      {text}
      {words.at !== undefined && ` (${words.at})`}
    </span>
  );
}

function PriceCell({ offer, now }: { offer: ProviderOffer; now: number }) {
  const { locale } = useProviderLocale();
  const words = offerPriceText(locale, priceInputOf(offer, locale));
  return (
    <>
      <span className="catalog-line">
        <strong>
          <PriceLine parts={words.parts} />
        </strong>
      </span>
      {words.notes.map((note) => (
        <span key={note} className="catalog-line muted">
          {note}
        </span>
      ))}
      <Freshness stamp={offer.price} validUntil={offer.validUntil} now={now} />
    </>
  );
}

type StockProps = {
  offer: ProviderOffer;
  now: number;
  allowed: CardActions;
  actions: OfferActions;
};

/** A product's stock with "Save stock" (never on change, E-UX5); a service's details stamp. */
function StockCell({ offer, now, allowed, actions }: StockProps) {
  const { locale } = useProviderLocale();
  const id = useId();
  const start = offer.stock?.status ?? UNKNOWN;
  const [chosen, setChosen] = useState(start === UNKNOWN ? "" : start);
  if (offer.serviceDetails !== null)
    return (
      <>
        <span className="catalog-line">{tp(locale, "wp.catalog.details")}</span>
        <Freshness stamp={offer.serviceDetails} validUntil={offer.validUntil} now={now} />
        {allowed.confirmDetails && (
          <ActionButton actions={actions} offer={offer} part="details">
            {tp(locale, "wp.catalog.detailsStillCorrect")}
          </ActionButton>
        )}
      </>
    );
  if (offer.stock === null) return null;
  const choose = (value: string) => {
    setChosen(value);
    actions.forget(offer.id, "stock");
  };
  return (
    <>
      <span className="catalog-line">{stockWords(locale, offer.stock.status)}</span>
      <Freshness stamp={offer.stock} validUntil={offer.validUntil} now={now} isStock />
      {allowed.saveStock && (
        <span className="catalog-line">
          <label htmlFor={id} className="visually-hidden">
            <Titled text={tp(locale, "wp.catalog.stockFor")} name={offerNameOf(offer, locale)} />
          </label>
          <select id={id} value={chosen} onChange={(event) => choose(event.target.value)}>
            {start === UNKNOWN && (
              <option value="" disabled>
                {tp(locale, "wp.catalog.chooseStock")}
              </option>
            )}
            {STOCK_CHOICES.map((value) => (
              <option key={value} value={value}>
                {stockWords(locale, value)}
              </option>
            ))}
          </select>{" "}
          <ActionButton
            actions={actions}
            offer={offer}
            part="stock"
            stockStatus={chosen}
            isReady={chosen !== ""}
          >
            {tp(locale, "wp.catalog.saveStock")}
          </ActionButton>
        </span>
      )}
    </>
  );
}

type ActionProps = {
  actions: OfferActions;
  offer: ProviderOffer;
  part: "price" | "details" | "stock" | "publish" | "pause";
  stockStatus?: string;
  /** False while the action has nothing to send yet (no stock chosen). */
  isReady?: boolean;
  children: React.ReactNode;
};

function ActionButton(props: ActionProps) {
  const { actions, offer, part, stockStatus, isReady = true, children } = props;
  const isSending = actions.sending === offer.id;
  return (
    <button
      type="button"
      disabled={actions.sending !== null || !isReady}
      aria-busy={isSending || undefined}
      aria-describedby={nameIdOf(offer.id)}
      onClick={() => void actions.run(part, offer, stockStatus)}
    >
      {children}
    </button>
  );
}

/** Why the row offers less: suspended, ended, its category closed, or only the owner publishes. */
function StatusReason({
  offer,
  use,
  allowed,
}: {
  offer: ProviderOffer;
  use: CategoryUse;
  allowed: CardActions;
}) {
  const { locale } = useProviderLocale();
  const reason =
    offer.status === SUSPENDED
      ? "wp.catalog.suspended"
      : offer.status === EXPIRED
        ? "wp.catalog.expired"
        : use === "closed"
          ? "wp.catalog.categoryReadOnly"
          : allowed.publish === "after-verification"
            ? "wp.catalog.publishAfterVerification"
            : null;
  return reason === null ? null : <p className="muted">{tp(locale, reason)}</p>;
}

type MoreProps = Pick<Props, "offer" | "actions" | "onDelete"> & { allowed: CardActions };

function MoreActions({ offer, allowed, actions, onDelete }: MoreProps) {
  const { locale } = useProviderLocale();
  if (allowed.publish !== "yes" && !allowed.pause && !allowed.remove) return null;
  return (
    <details className="catalog-more">
      <summary>
        <Titled text={tp(locale, "wp.catalog.more")} name={offerNameOf(offer, locale)} />
      </summary>
      {allowed.publish === "yes" && (
        <ActionButton actions={actions} offer={offer} part="publish">
          {tp(locale, "wp.catalog.publish")}
        </ActionButton>
      )}
      {allowed.pause && (
        <ActionButton actions={actions} offer={offer} part="pause">
          {tp(locale, "wp.catalog.pause")}
        </ActionButton>
      )}
      {allowed.remove && (
        <button type="button" disabled={actions.sending !== null} onClick={() => onDelete(offer)}>
          {tp(locale, "wp.catalog.delete")}
        </button>
      )}
    </details>
  );
}
