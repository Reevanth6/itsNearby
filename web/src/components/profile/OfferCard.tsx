import Link from "next/link";
import { format, t, type Locale } from "@/lib/i18n";
import { offerPath } from "@/lib/offer-path";
import { cardPriceInput, offerPriceText } from "@/lib/offer-price";
import type { PublicOffer } from "@/lib/public-offers";
import { rentalStateText, rentalTone } from "@/lib/rental-text";
import { dateText, stockText, stockTone } from "@/lib/result-text";
import { guestsText } from "@/lib/stay";
import { PriceFact, StockFact } from "../OfferFacts";
import { IsolatedList } from "../PriceLine";

type OfferCardProps = {
  ref?: React.Ref<HTMLHeadingElement>;
  locale: Locale;
  offer: PublicOffer;
  branch: { id: string; slug: string | null };
  now: number;
  /** The heading's level under its section: 3 on the profile, 2 on the list. */
  level: 2 | 3;
};

/**
 * One product or service of a business (ST-066 design §3, SCR-MC-07): its title, brand and model,
 * price, stock and how long it is listed, each provider text isolated (S-84).
 */
export function OfferCard({ ref, locale, offer, branch, now, level }: OfferCardProps) {
  const Heading = level === 2 ? "h2" : "h3";
  const kind = [offer.brand, offer.model].filter((text) => text !== null);
  const stock = offer.stock === null ? null : stockText(locale, offer.stock);
  const until = dateText(locale, offer.validUntil);
  const guests = offer.stay === null ? null : guestsText(locale, offer.stay);
  return (
    <li className="result offer-card">
      <div className="result-top">
        <Heading ref={ref} tabIndex={ref === undefined ? undefined : -1}>
          <Link href={offerPath(locale, branch, offer)}>
            <bdi>{offer.title}</bdi>
          </Link>
        </Heading>
        <div className="result-price">
          <PriceFact
            words={offerPriceText(locale, cardPriceInput(offer.price))}
            price={offer.price}
            locale={locale}
            now={now}
          />
        </div>
      </div>
      {kind.length > 0 && (
        <p className="muted">
          <IsolatedList texts={kind} separator=" · " />
        </p>
      )}
      {offer.stock !== null && stock !== null && (
        <div className="result-states">
          <div className={`state ${stockTone(offer.stock)}`}>
            <StockFact text={stock} stock={offer.stock} locale={locale} now={now} />
          </div>
        </div>
      )}
      {offer.availability !== null && (
        <div className="result-states">
          {guests !== null && <p className="state guests">{guests}</p>}
          <p className={`state ${rentalTone(offer.availability.state)}`}>
            {rentalStateText(locale, offer.availability, now)}
          </p>
        </div>
      )}
      {until !== null && (
        <p className="muted">{format(t(locale, "offer.listedUntil"), { date: until })}</p>
      )}
    </li>
  );
}
