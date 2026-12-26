import Link from "next/link";
import { Fragment } from "react";
import { Icon } from "@/components/Icon";
import { profilePath } from "@/lib/branch-path";
import { openStateText } from "@/lib/card-hours";
import type { CardRental } from "@/lib/card-rental";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import { offerPath } from "@/lib/offer-path";
import { cardPriceInput, offerPriceText } from "@/lib/offer-price";
import { AVAILABLE } from "@/lib/rental-availability";
import { rentalAsksText, rentalStateText, rentalTone } from "@/lib/rental-text";
import {
  confirmedText,
  placeText,
  priceConfirmedText,
  stockConfirmedText,
  stockText,
  stockTone,
  type PlaceText,
} from "@/lib/result-text";
import type { ResultCard as Card } from "@/lib/search-answer";
import { guestsText } from "@/lib/stay";
import { PriceFact, StockFact } from "../OfferFacts";
import { IsolatedList } from "../PriceLine";
import { CardActions } from "./CardActions";

type ResultCardProps = {
  ref?: React.Ref<HTMLLIElement>;
  locale: Locale;
  card: Card;
  now: number;
  /** 1-based, across the pages loaded: sent with a Call tap (ENG-04). */
  rankPosition: number;
};

/**
 * One result (UX `ResultCard.ExactOffer`, `.Business`, `.PotentialSeller`). It shows what the API
 * sends and nothing about a plan or payment (SRCH-04.1). Its title links to the offer's page, or
 * to the branch's profile, by slug when the answer has one (ST-042, UX-WEB-02: no redirect); Call
 * and Directions sit under it, outside the link.
 */
export function ResultCard({ ref, locale, card, now, rankPosition }: ResultCardProps) {
  const price = card.price === null ? null : offerPriceText(locale, cardPriceInput(card.price));
  const stock = card.stock === null ? null : stockText(locale, card.stock);
  const rental = card.rental === null ? null : rentalWordsOf(locale, card.rental, now);
  const open = card.hours === null ? null : openStateText(locale, card.hours, now);
  const place = placeText(locale, card);
  const labels = trustLabelsOf(card);
  // What an offer is, its title says; a business is known by its categories.
  const kind =
    card.offer === null
      ? card.categories.map((category) => category.name)
      : [card.brand, card.model].filter((text) => text !== null);
  // An offer's card is titled by the offer, so the shop has a line of its own; any other is the shop.
  // An answer without the shop's name falls back to the title, which isn't said twice.
  const shopName = card.offer === null || card.name === card.title ? null : card.name;
  const profileHref = profilePath(locale, card.branchId, card.slug);
  // DEC-073 item 1: an offer's card opens the offer; its actions stay the business's.
  const branch = { id: card.branchId, slug: card.slug };
  const titleHref = card.offer === null ? profileHref : offerPath(locale, branch, card.offer);
  // Read as one (02 §2.1 a11y.result_card): what it is, its price and stock, each with how sure it
  // is, whose it is and where, whether it is open, and its labels.
  const spokenCard = present([
    card.title,
    price?.spoken ?? null,
    card.price && priceConfirmedText(locale, card.price, now),
    stock,
    stock && card.stock && stockConfirmedText(locale, card.stock, now),
    rental?.guests ?? null,
    rental?.state ?? null,
    rental?.asks ?? null,
    shopName,
    card.localityName,
    place?.spoken ?? null,
    open,
    ...labels.map((key) => t(locale, key)),
  ]);

  return (
    <li ref={ref} className={card.kind === "POTENTIAL_SELLER" ? "result may-sell" : "result"}>
      <article aria-label={spokenCard.join(", ")}>
        <div className="result-top">
          <h3>
            <Link href={titleHref}>
              <bdi>{card.title}</bdi>
            </Link>
          </h3>
          {/* Price and stock each with their own freshness (UX-DS-04, CAT-06). */}
          {price !== null && card.price !== null && (
            <div className="result-price">
              <PriceFact words={price} price={card.price} locale={locale} now={now} />
            </div>
          )}
        </div>
        {/* Each provider text isolated, never joined into one string (S-84). */}
        {kind.length > 0 && (
          <p className="muted">
            <IsolatedList texts={kind} separator=" · " />
          </p>
        )}
        <ShopLine name={shopName} localityName={card.localityName} place={place} />
        <div className="result-states">
          {stock !== null && card.stock !== null && (
            <div className={`state ${stockTone(card.stock)}`}>
              <StockFact text={stock} stock={card.stock} locale={locale} now={now} />
            </div>
          )}
          {rental !== null && rental.guests !== null && (
            <p className="state guests">{rental.guests}</p>
          )}
          {rental !== null && <p className={`state ${rental.tone}`}>{rental.state}</p>}
          {open !== null && card.hours !== null && (
            <p className={`state ${card.hours.isOpen ? "good" : "bad"}`}>{open}</p>
          )}
        </div>
        {rental !== null && rental.asks !== null && <p className="muted">{rental.asks}</p>}
        {card.rating !== null && <p>{format(t(locale, "card.rating"), card.rating)}</p>}
        {card.disclaimer !== null && <p className="muted">{card.disclaimer}</p>}
        {labels.length > 0 && (
          <ul className="labels">
            {labels.map((key) => (
              <li key={key} className={key === "trust.verifiedProvider" ? "verified" : undefined}>
                {CONFIRMED_LABELS.includes(key) && <Icon name="check" />}
                {t(locale, key)}
              </li>
            ))}
          </ul>
        )}
        <CardActions
          locale={locale}
          card={card}
          profileHref={profileHref}
          rankPosition={rankPosition}
        />
      </article>
    </li>
  );
}

/** "Available now · Confirmed today": only what is current says when it was said. */
function rentalWordsOf(locale: Locale, rental: CardRental, now: number) {
  const { availability } = rental;
  const words = rentalStateText(locale, availability, now);
  const confirmed =
    availability.state === AVAILABLE ? confirmedText(locale, availability.confirmedAt, now) : null;
  return {
    guests: rental.stay === null ? null : guestsText(locale, rental.stay),
    state: confirmed === null ? words : `${words} · ${confirmed}`,
    tone: rentalTone(availability.state),
    asks: rentalAsksText(locale, rental),
  };
}

/** The labels that say something was checked, with a tick; the others are warnings. */
const CONFIRMED_LABELS: CopyKey[] = ["trust.providerConfirmed", "trust.verifiedProvider"];

type ShopLineProps = {
  name: string | null;
  localityName: string | null;
  place: PlaceText | null;
};

/**
 * "Sharma Electricals · Indiranagar · 600 m". "~2.4 km" is hidden from screen readers, which hear
 * its spoken twin instead (ST-051 UX §19), as ContactActions does with its hidden names.
 */
function ShopLine({ name, localityName, place }: ShopLineProps) {
  const parts = [
    name !== null && (
      <strong key="name">
        <bdi>{name}</bdi>
      </strong>
    ),
    localityName !== null && <bdi key="locality">{localityName}</bdi>,
    place !== null && <Place key="place" place={place} />,
  ].filter((part) => part !== false);
  if (parts.length === 0) return null;
  return (
    <p className="result-shop">
      {parts.map((part, index) => (
        <Fragment key={part.key}>
          {index > 0 && " · "}
          {part}
        </Fragment>
      ))}
    </p>
  );
}

function Place({ place }: { place: PlaceText }) {
  if (place.spoken === place.shown) return <span>{place.shown}</span>;
  return (
    <span>
      <span aria-hidden="true">{place.shown}</span>
      <span className="visually-hidden">{place.spoken}</span>
    </span>
  );
}

/** 02 §1.1's labels, as text: colour is never the only sign (UX-DS-01). */
function trustLabelsOf(card: Card): CopyKey[] {
  const isFresh = card.price?.freshness === "FRESH" || card.stock?.freshness === "FRESH";
  const labels: (CopyKey | false)[] = [
    card.kind === "POTENTIAL_SELLER" && "trust.maySell",
    // A rental's own line says what was confirmed: a fresh rent isn't an item that can be had.
    card.kind === "EXACT_OFFER" && isFresh && card.rental === null && "trust.providerConfirmed",
    card.isVerifiedProvider && "trust.verifiedProvider",
    !card.isManaged && "trust.unmanaged",
  ];
  return labels.filter((label) => label !== false);
}

function present(parts: readonly (string | null)[]): string[] {
  return parts.filter((part) => part !== null);
}
