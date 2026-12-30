import Link from "next/link";
import { when } from "@/components/admin/branches/format";
import { PriceFact, StockFact } from "@/components/OfferFacts";
import { offerPath } from "@/lib/offer-path";
import { cardPriceInput, offerPriceText } from "@/lib/offer-price";
import type { PublicOffer } from "@/lib/public-offers";
import { stockText } from "@/lib/result-text";

/**
 * The item a report is about, as customers see it now (BUG-055): the price in dispute, in their
 * words, and the moment the shop confirmed it, which staff compare with the reports' own. Part of
 * the list "What customers see".
 */
export function OfferNow({ offer, branchId }: { offer: PublicOffer | null; branchId: string }) {
  if (offer === null)
    return (
      <>
        <dt>Item</dt>
        <dd>Customers can&apos;t see this item now.</dd>
      </>
    );
  const shown = { locale: "en" as const, now: Date.now() };
  const stock = offer.stock === null ? null : stockText("en", offer.stock);
  return (
    <>
      <dt>Item</dt>
      <dd>
        <Link href={offerPath("en", { id: branchId, slug: null }, offer)}>
          <bdi>{offer.title}</bdi>
        </Link>
      </dd>
      <dt>Price</dt>
      <dd>
        <PriceFact
          words={offerPriceText("en", cardPriceInput(offer.price))}
          price={offer.price}
          isPerPerson={offer.stay !== null && offer.stay.guests !== null}
          {...shown}
        />
      </dd>
      <dt>Price confirmed by the shop</dt>
      <dd>{offer.price.confirmedAt === null ? "Not yet" : when(offer.price.confirmedAt)}</dd>
      {offer.stock !== null && stock !== null && (
        <>
          <dt>Stock</dt>
          <dd>
            <StockFact text={stock} stock={offer.stock} {...shown} />
          </dd>
        </>
      )}
    </>
  );
}
