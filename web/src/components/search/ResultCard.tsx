import Link from "next/link";
import { profilePath } from "@/lib/branch-path";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import { confirmedAtText, confirmedText, placeText, priceText, stockText } from "@/lib/result-text";
import type { ResultCard as Card, CardPrice } from "@/lib/search-answer";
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
  const price = card.price === null ? null : priceText(locale, card.price);
  const stock = card.stock === null ? null : stockText(locale, card.stock);
  const place = placeText(locale, card);
  const labels = trustLabelsOf(card).map((key) => t(locale, key));
  const kind = [card.brand, card.model, ...card.categories.map((category) => category.name)];
  const profileHref = profilePath(locale, card.branchId, card.slug);

  return (
    <li ref={ref} className="result">
      {/* Read as one (02 §2.1 a11y.result_card): what it is, its price, where, and its labels. */}
      <article aria-label={present([card.title, price, stock, place, ...labels]).join(", ")}>
        <h3>
          <Link href={profileHref}>{card.title}</Link>
        </h3>
        <p className="muted">{present(kind).join(" · ")}</p>
        {/* Price and stock each with their own freshness (UX-DS-04, CAT-06). */}
        {price !== null && <Fact text={price} confirmed={card.price} locale={locale} now={now} />}
        {stock !== null && (
          // Stale stock's own text says so, in place of the status (01 §3.3).
          <Fact
            text={stock}
            confirmed={card.stock?.freshness === "STALE" ? null : card.stock}
            locale={locale}
            now={now}
          />
        )}
        {place !== null && <p>{place}</p>}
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

type Confirmed = Pick<CardPrice, "confirmedAt" | "freshness">;
type ConfirmationProps = { confirmed: Confirmed; locale: Locale; now: number };
type FactProps = { text: string; confirmed: Confirmed | null; locale: Locale; now: number };

/** A price or a stock status, with when the provider last confirmed it. */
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
