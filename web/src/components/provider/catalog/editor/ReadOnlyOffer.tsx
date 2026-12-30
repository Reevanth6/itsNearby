"use client";

import { tpAs } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import {
  attributeEntries,
  batchEntries,
  brandEntries,
  descriptionEntries,
  moreEntries,
  nameEntries,
  priceEntries,
  stockEntries,
  ValueList,
  type Entry,
} from "./EditParts";
import { canConfirmOf, StampLine, type StampContext } from "./EditStamps";
import { Group } from "./fields";
import { SERVICE } from "./offer-draft";
import { drawsBrand } from "./offer-edit";

// The offer drawn as text (ST-053 slice e3a; design §43.11 item 3; E3-UX5, S-105): each group's
// legend, its stamp, and a list of label and value; no input and no Save. "Still correct" follows
// the list's rules (`cardActionsOf`): a closed category still confirms, a SUSPENDED offer doesn't.

export function ReadOnlyOffer(props: StampContext) {
  const { locale, model, words } = props;
  const { offer, held, category } = model.base;
  const isService = offer.kind === SERVICE;
  const list = (entries: readonly Entry[]) => <ValueList locale={locale} entries={entries} />;
  const stamp = offer.serviceDetails;
  const details = attributeEntries(held, category, locale, false);
  return (
    <>
      <Group legend={tp(locale, "wp.offer.price.legend")}>
        <StampLine
          {...props}
          part="price"
          stamp={offer.price}
          isChanged={false}
          canConfirm={canConfirmOf("price", props)}
        />
        {list(priceEntries(offer, locale))}
      </Group>
      {offer.stock !== null && (
        <Group legend={tp(locale, "wp.offer.stock.legend")}>
          <StampLine
            {...props}
            part="stock"
            stamp={offer.stock}
            isChanged={false}
            canConfirm={canConfirmOf("stock", props)}
          />
          {list(stockEntries(offer, locale))}
        </Group>
      )}
      {isService && (
        <Group legend={tpAs(locale, words, "wp.catalog.details")}>
          {stamp !== null && (
            <StampLine
              {...props}
              part="details"
              stamp={stamp}
              isChanged={false}
              canConfirm={canConfirmOf("details", props)}
            />
          )}
          {list([...descriptionEntries(held, locale), ...details, ...batchEntries(held, locale)])}
        </Group>
      )}
      <Group legend={tp(locale, "wp.offer.edit.names.legend")}>
        {list(nameEntries(held, locale))}
      </Group>
      {!isService && (
        <Group legend={tp(locale, "wp.offer.edit.description.legend")}>
          {list(descriptionEntries(held, locale))}
        </Group>
      )}
      <IdentityText {...props} />
      {!isService && details.length > 0 && (
        <Group legend={tp(locale, "wp.offer.attrs.legend")}>{list(details)}</Group>
      )}
      <Group legend={tp(locale, "wp.offer.more.legend")}>
        {list(moreEntries(held, words, locale))}
      </Group>
    </>
  );
}

/** What makes it this product, as text, where the form would draw it (DEC-112). */
function IdentityText({ locale, model, words }: StampContext) {
  const { held, category } = model.base;
  const entries = [
    ...(drawsBrand(model.base, held) ? brandEntries(held, locale) : []),
    ...attributeEntries(held, category, locale, true),
  ];
  if (entries.length === 0) return null;
  return (
    <Group legend={tpAs(locale, words, "wp.offer.attrs.identity")}>
      <ValueList locale={locale} entries={entries} />
    </Group>
  );
}
