import { t, type Locale } from "@/lib/i18n";
import type { PriceWords } from "@/lib/offer-price";
import { confirmedAtText, priceConfirmedText, stockConfirmedText } from "@/lib/result-text";
import type { CardPrice, CardStock } from "@/lib/search-answer";
import { PriceLine } from "./PriceLine";

// An offer's price and stock as every customer screen shows them (ST-066 design §3; UX-DS-04,
// CAT-06): each fact with its own freshness, in the same words on a search card and a profile.

type Moment = { locale: Locale; now: number };

/** The price, its unit isolated, when it was last confirmed, and its notes. */
export function PriceFact({
  words,
  price,
  locale,
  now,
  isPerPerson = false,
}: Moment & { words: PriceWords; price: CardPrice; isPerPerson?: boolean }) {
  return (
    <>
      <p>
        <strong>
          <PriceLine parts={words.parts} />
        </strong>
        {/* A PG's rent is a person's, not the room's (ST-114). */}
        {isPerPerson && <span className="muted"> {t(locale, "stay.perPerson")}</span>}
        <Confirmation
          text={priceConfirmedText(locale, price, now)}
          at={confirmedAtText(locale, price.confirmedAt)}
        />
      </p>
      {words.notes.map((note) => (
        <p key={note} className="muted">
          {note}
        </p>
      ))}
    </>
  );
}

/** A stock status, with when the provider last confirmed it. */
export function StockFact({
  text,
  stock,
  locale,
  now,
}: Moment & { text: string; stock: CardStock }) {
  return (
    <p>
      <strong>{text}</strong>
      <Confirmation
        text={stockConfirmedText(locale, stock, now)}
        at={confirmedAtText(locale, stock.confirmedAt)}
      />
    </p>
  );
}

function Confirmation({ text, at }: { text: string | null; at: string | undefined }) {
  if (text === null) return null;
  return (
    <span className="muted" title={at}>
      <span className="separator"> · </span>
      {text}
    </span>
  );
}
