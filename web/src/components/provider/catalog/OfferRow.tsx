"use client";

import Link from "next/link";
import { useId, useState } from "react";
import { IsolatedList, PriceLine } from "@/components/PriceLine";
import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import { offerPriceText } from "@/lib/offer-price";
import {
  EXPIRED,
  PRODUCT,
  STOCK_CHOICES,
  UNKNOWN_STOCK as UNKNOWN,
  SUSPENDED,
  type ProviderOffer,
} from "@/lib/offers-api";
import { AvailabilityControl } from "./AvailabilityControl";
import {
  cardActionsOf,
  type CardActions,
  type CatalogRights,
  type CategoryUse,
} from "./catalog-access";
import { offerNameOf, priceInputOf, statusWords, stockWords } from "./catalog-text";
import { useScope } from "./editor/editor-page-parts";
import { useOfferNotice, type StartFocus } from "./offer-notice";
import { NoticeLine } from "./OfferNotice";
import { Freshness } from "./Stamp";
import { Titled } from "./Titled";
import { offerKindOf, type CategoryLookup } from "./useCategoryNames";
import { nameIdOf, titleIdOf, type OfferActions } from "./useOfferActions";
import { useBusinessWords } from "../business-words";
import { offerEditPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";

// One offer in the catalog list (ST-053 slice e1; design §38.2 item 4, §38.10; UX E-UX4, E-UX5,
// E-UX14; security S-76, S-84): its title, brand and model each in its own <bdi>, the price as
// customers read it, each value's freshness beside it, the status, and only the actions the
// person and the offer allow. Its refusals are said in it (OfferNotice).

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
  // DEC-112: the list's own words are its business's; a row's are its category's.
  const listKind = useBusinessWords().kind;
  const kind = offerKindOf(categoryName, offer, listKind);
  const allowed = cardActionsOf(offer, rights, use);
  const label = (key: Parameters<typeof tp>[1]) => tp(locale, key);
  // §43.5 item 18, E3-UX7 a: only a writer gets the links that change, and only where the editor
  // can (a category that is open, an offer not suspended).
  const canChange = rights.canWrite && use === "open" && offer.status !== SUSPENDED;
  return (
    <tr role="row">
      <th role="rowheader" scope="row" id={titleIdOf(offer.id)} tabIndex={-1}>
        {/* E-UX5, E3-UX7a: the title opens the editor, read-only for a person who can't write. */}
        <Link href={offerEditPath(offer.businessId, offer.branchId, offer.id)}>
          <bdi id={nameIdOf(offer.id)} lang={name.lang}>
            {name.text}
          </bdi>
        </Link>
        <ItemFacts offer={offer} kind={kind} categoryName={categoryName} />
      </th>
      <td role="cell" data-label={label("wp.catalog.price")}>
        <PriceCell offer={offer} now={now} />
        {allowed.confirmPrice && (
          <ActionButton actions={actions} offer={offer} part="price">
            {label("wp.catalog.priceStillCorrect")}
          </ActionButton>
        )}
        {canChange && (
          <EditLink offer={offer} focus="price">
            {label("wp.catalog.changePrice")}
          </EditLink>
        )}
      </td>
      <td role="cell" data-label={tpAs(locale, listKind, "wp.catalog.column.stock")}>
        {/* A new version starts each control again from what is saved now. */}
        <AvailabilityControl
          key={`availability-${offer.version}`}
          offer={offer}
          kind={kind}
          now={now}
          canSet={allowed.setAvailability}
          actions={actions}
        />
        <StockCell
          key={offer.version}
          offer={offer}
          kind={kind}
          now={now}
          allowed={allowed}
          actions={actions}
        />
      </td>
      <td role="cell" data-label={label("wp.catalog.filter.status")}>
        <p>{statusWords(locale, offer.status)}</p>
        <StatusReason offer={offer} kind={kind} use={use} allowed={allowed} />
        {canChange && offer.status === EXPIRED && (
          <EditLink offer={offer} focus="renew">
            {label("wp.catalog.renew")}
          </EditLink>
        )}
        <MoreActions offer={offer} allowed={allowed} actions={actions} onDelete={onDelete} />
        <NoticeLine
          offer={offer}
          kind={kind}
          shown={actions.noticeFor(offer)}
          sending={actions.sending}
        />
      </td>
    </tr>
  );
}

/**
 * "Change price" or "Renew" (E3-UX7 a, S-104): the editor, told where to start through the shell's
 * store, never the URL (S-93); named by the row's title, as each action is, and 48 px.
 */
function EditLink(props: { offer: ProviderOffer; focus: StartFocus; children: string }) {
  const { offer } = props;
  const notices = useOfferNotice();
  const scope = useScope(offer.branchId);
  return (
    <span className="catalog-line">
      <Link
        href={offerEditPath(offer.businessId, offer.branchId, offer.id)}
        className="catalog-link"
        aria-describedby={nameIdOf(offer.id)}
        onClick={(event) => {
          // A modified or middle click opens another tab, whose store is its own (S-116).
          const isElsewhere =
            event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey;
          if (!isElsewhere) notices.putFocus(scope, offer.id, props.focus);
        }}
      >
        {props.children}
      </Link>
    </span>
  );
}

type FactsProps = Pick<Props, "offer" | "categoryName"> & { kind: BusinessKind };

/** Brand and model, then the kind and the category, each provider text isolated (S-84). */
function ItemFacts({ offer, kind, categoryName }: FactsProps) {
  const { locale } = useProviderLocale();
  const identity = [offer.brand, offer.model].filter((text) => text !== null && text !== "");
  const facts = categoryName(offer.categoryId);
  const tag = tpAs(
    locale,
    kind,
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
        {tag}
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
  kind: BusinessKind;
  now: number;
  allowed: CardActions;
  actions: OfferActions;
};

/** A product's stock with "Save stock" (never on change, E-UX5); a service's details stamp. */
function StockCell({ offer, kind, now, allowed, actions }: StockProps) {
  const { locale } = useProviderLocale();
  const id = useId();
  const start = offer.stock?.status ?? UNKNOWN;
  const [chosen, setChosen] = useState(start === UNKNOWN ? "" : start);
  if (offer.serviceDetails !== null)
    return (
      <>
        <span className="catalog-line">{tpAs(locale, kind, "wp.catalog.details")}</span>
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
  kind,
  use,
  allowed,
}: {
  offer: ProviderOffer;
  kind: BusinessKind;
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
  return reason === null ? null : <p className="muted">{tpAs(locale, kind, reason)}</p>;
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
