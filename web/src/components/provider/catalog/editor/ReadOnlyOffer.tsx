"use client";

import { tp } from "@/lib/copy-provider";
import {
  attributeEntries,
  batchEntries,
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
import { SERVICE, kindOf } from "./offer-draft";

// The offer drawn as text (ST-053 slice e3a; design §43.11 item 3; E3-UX5, S-105): each group's
// legend, its stamp, and a list of label and value; no input and no Save. "Still correct" follows
// the list's rules (`cardActionsOf`): a closed category still confirms, a SUSPENDED offer doesn't.

export function ReadOnlyOffer(props: StampContext) {
  const { locale, model } = props;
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
        <Group legend={tp(locale, "wp.catalog.details")}>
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
      <Group legend={tp(locale, "wp.offer.more.legend")}>{list(moreEntries(held, locale))}</Group>
    </>
  );
}

/** What makes it this product, as text: the brand, the model and the identity details. */
function IdentityText(props: StampContext) {
  const { locale, model } = props;
  const isService = kindOf(model.base.category, model.draft) === SERVICE;
  return (
    <Group
      legend={tp(locale, isService ? "wp.offer.attrs.identityService" : "wp.offer.attrs.identity")}
    >
      <ValueList
        locale={locale}
        entries={attributeEntries(model.base.held, model.base.category, locale, true)}
      />
    </Group>
  );
}
