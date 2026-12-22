import Link from "next/link";
import { profilePath } from "@/lib/branch-path";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import { cardPriceInput, offerPriceText, type PriceWords } from "@/lib/offer-price";
import {
  confirmedAtText,
  confirmedText,
  placeText,
  stockText,
  type PlaceText,
} from "@/lib/result-text";
import type { ResultCard as Card, CardPrice } from "@/lib/search-answer";
import { IsolatedList, PriceLine } from "../PriceLine";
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
 * sends and nothing about a plan or payment (SRCH-04.1). Its title links to the branch's profile,
 * by slug when the answer has one (ST-042, UX-WEB-02: no redirect); Call and Directions sit under
 * it, outside the link.
 */
export function ResultCard({ ref, locale, card, now, rankPosition }: ResultCardProps) {
  const price = card.price === null ? null : offerPriceText(locale, cardPriceInput(card.price));
  const stock = card.stock === null ? null : stockText(locale, card.stock);
  const place = placeText(locale, card);
  const labels = trustLabelsOf(card).map((key) => t(locale, key));
  const kind = [card.brand, card.model, ...card.categories.map((category) => category.name)];
  const profileHref = profilePath(locale, card.branchId, card.slug);
  // Read as one (02 §2.1 a11y.result_card): what it is, its price, where, and its labels.
  const spokenCard = present([
    card.title,
    price?.spoken ?? null,
    stock,
    place?.spoken ?? null,
    ...labels,
  ]);

  return (
    <li ref={ref} className="result">
      <article aria-label={spokenCard.join(", ")}>
        <h3>
          <Link href={profileHref}>
            <bdi>{card.title}</bdi>
          </Link>
        </h3>
        {/* Each provider text isolated, never joined into one string (S-84). */}
        <p className="muted">
          <IsolatedList texts={present(kind)} separator=" · " />
        </p>
        {/* Price and stock each with their own freshness (UX-DS-04, CAT-06). */}
        {price !== null && (
          <PriceFact price={price} confirmed={card.price} locale={locale} now={now} />
        )}
        {stock !== null && (
          // Stale stock's own text says so, in place of the status (01 §3.3).
          <Fact
            text={stock}
            confirmed={card.stock?.freshness === "STALE" ? null : card.stock}
            locale={locale}
            now={now}
          />
        )}
        {place !== null && <Place place={place} />}
        {card.rating !== null && <p>{format(t(locale, "card.rating"), card.rating)}</p>}
        {card.disclaimer !== null && <p className="muted">{card.disclaimer}</p>}
        {labels.length > 0 && (
          <ul className="labels">
            {labels.map((label) => (
              <li key={label}>{label}</li>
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

/**
 * Where the provider is. "~2.4 km" is hidden from screen readers, which hear its spoken twin
 * instead (ST-051 UX §19), as ContactActions does with its hidden names.
 */
function Place({ place }: { place: PlaceText }) {
  if (place.spoken === place.shown) return <p>{place.shown}</p>;
  return (
    <p>
      <span aria-hidden="true">{place.shown}</span>
      <span className="visually-hidden">{place.spoken}</span>
    </p>
  );
}

type Confirmed = Pick<CardPrice, "confirmedAt" | "freshness">;
type ConfirmationProps = { confirmed: Confirmed; locale: Locale; now: number };
type FactProps = { text: string; confirmed: Confirmed | null; locale: Locale; now: number };

/** The price, its unit isolated, with its notes and when it was last confirmed. */
function PriceFact({ price, confirmed, ...rest }: Omit<FactProps, "text"> & { price: PriceWords }) {
  return (
    <>
      <p>
        <strong>
          <PriceLine parts={price.parts} />
        </strong>
        {confirmed !== null && <Confirmation confirmed={confirmed} {...rest} />}
      </p>
      {price.notes.map((note) => (
        <p key={note} className="muted">
          {note}
        </p>
      ))}
    </>
  );
}

/** A stock status, with when the provider last confirmed it. */
function Fact({ text, confirmed, ...rest }: FactProps) {
  return (
    <p>
      <strong>{text}</strong>
      {confirmed !== null && <Confirmation confirmed={confirmed} {...rest} />}
    </p>
  );
}

function Confirmation({ confirmed, locale, now }: ConfirmationProps) {
  const text = confirmedText(locale, confirmed, now);
  if (text === null) return null;
  return (
    <span className="muted" title={confirmedAtText(locale, confirmed.confirmedAt)}>
      {" "}
      · {text}
    </span>
  );
}

/** 02 §1.1's labels, as text: colour is never the only sign (UX-DS-01). */
function trustLabelsOf(card: Card): CopyKey[] {
  const isFresh = card.price?.freshness === "FRESH" || card.stock?.freshness === "FRESH";
  const labels: (CopyKey | false)[] = [
    card.kind === "POTENTIAL_SELLER" && "trust.maySell",
    card.kind === "EXACT_OFFER" && isFresh && "trust.providerConfirmed",
    card.isVerifiedProvider && "trust.verifiedProvider",
    !card.isManaged && "trust.unmanaged",
  ];
  return labels.filter((label) => label !== false);
}

function present(parts: readonly (string | null)[]): string[] {
  return parts.filter((part) => part !== null);
}
