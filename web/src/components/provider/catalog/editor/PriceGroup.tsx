"use client";

import { PriceLine } from "@/components/PriceLine";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { offerPriceText, type PriceInput } from "@/lib/offer-price";
import type { PriceType } from "@/lib/price-types";
import { Group, RadioGroup, TextField } from "./fields";
import { frameOf, type PartProps } from "./form-parts";
import { priceFieldsOf, priceTypesFor, type OfferDraft } from "./offer-draft";
import { AMOUNT_LABELS } from "./offer-labels";
import { MAX_MIN_HOURS, readAmount, readWhole } from "./offer-numbers";

// The price (ST-053 slice e2; design §41.10 "The form", D-E2-3, E2-UX4, E2-UX8): the types the
// category takes for this kind, each explained, then only the fields that type takes, and a static
// "Customers will see" in the customer site's own words (`offerPriceText`, D-E17).

const PRICE_PLACE = "{price}";

type AmountKey = "amount" | "maxAmount" | "mrp";
const AMOUNT_HINTS: Record<AmountKey, ProviderCopyKey> = {
  amount: "wp.offer.price.amountHint",
  maxAmount: "wp.offer.price.maxHint",
  mrp: "wp.offer.price.mrpHint",
};
const amountChange = (key: AmountKey, value: string): Partial<OfferDraft> =>
  key === "amount"
    ? { amount: value }
    : key === "maxAmount"
      ? { maxAmount: value }
      : { mrp: value };

export function PriceGroup(props: PartProps) {
  const { locale, draft, category, kind, update } = props;
  if (kind === null) return null;
  const type = draft.priceType;
  const fields = priceFieldsOf(type, kind);
  const options = priceTypesFor(category.rules, kind).map((value) => ({
    value,
    label: tp(locale, `wp.offer.price.type.${value}`),
    hint: tp(locale, `wp.offer.price.type.${value}.hint`),
  }));
  const amount = (field: string, label: ProviderCopyKey, key: AmountKey, isRequired = false) => (
    <TextField
      {...frameOf(props, field, label, { hint: AMOUNT_HINTS[key], isRequired })}
      value={draft[key]}
      onChange={(value) => update(amountChange(key, value))}
      isRupees
      inputMode="decimal"
    />
  );
  return (
    <Group legend={tp(locale, "wp.offer.price.legend")} header={props.edit?.headerOf("price")}>
      <RadioGroup
        {...frameOf(props, "priceType", "wp.offer.price.type", { isRequired: true })}
        options={options}
        value={type ?? ""}
        onChange={(value) => update({ priceType: value as PriceType })}
      />
      {type !== null &&
        type !== "QUOTE" &&
        amount("priceAmount", AMOUNT_LABELS[type], "amount", true)}
      {fields.maxAmount && amount("priceMaxAmount", "wp.offer.price.max", "maxAmount")}
      {fields.unit && (
        <>
          <TextField
            {...frameOf(props, "priceUnit", "wp.offer.price.unit", {
              hint: "wp.offer.price.unitHint",
            })}
            value={draft.unit}
            onChange={(value) => update({ unit: value })}
          />
          <TextField
            {...frameOf(props, "priceUnitKn", "wp.offer.price.unitKn", {
              hint: "wp.offer.price.unitKnHint",
            })}
            value={draft.unitKn}
            onChange={(value) => update({ unitKn: value })}
          />
        </>
      )}
      {fields.minHours && (
        <TextField
          {...frameOf(props, "priceMinHours", "wp.offer.price.minHours", {
            hint: "wp.offer.price.minHoursHint",
          })}
          value={draft.minHours}
          onChange={(value) => update({ minHours: value })}
          inputMode="numeric"
        />
      )}
      {fields.mrp && amount("mrpAmount", "wp.offer.price.mrp", "mrp")}
      <Preview {...props} />
      {/* On edit the price's stamp says what a save confirms (E3-UX3). */}
      {type !== null && props.edit === undefined && (
        <p className="offer-hint">{tp(locale, "wp.offer.price.confirms")}</p>
      )}
    </Group>
  );
}

/** "Customers will see: ₹2,499 / month", once the price reads; static, so it is never announced. */
function Preview(props: PartProps) {
  const input = previewInputOf(props);
  if (input === null) return null;
  const words = offerPriceText(props.locale, input);
  const text = tp(props.locale, "wp.offer.price.preview", { price: PRICE_PLACE });
  const at = text.indexOf(PRICE_PLACE);
  return (
    <p className="offer-preview">
      {text.slice(0, at)}
      <PriceLine parts={words.parts} />
      {words.notes.map((note) => `, ${note}`).join("")}
      {text.slice(at + PRICE_PLACE.length)}
    </p>
  );
}

function previewInputOf({ draft, kind, locale }: PartProps): PriceInput | null {
  const type = draft.priceType;
  if (type === null) return null;
  const fields = priceFieldsOf(type, kind);
  const amount = readAmount(draft.amount);
  if (fields.amount && amount.status !== "read") return null;
  const valueOf = (isTaken: boolean, typed: string) => {
    const read = isTaken ? readAmount(typed) : null;
    return read?.status === "read" ? read.value : null;
  };
  const hours = fields.minHours ? readWhole(draft.minHours, 1, MAX_MIN_HOURS) : null;
  const unit = (locale === "kn" && draft.unitKn.trim() !== "" ? draft.unitKn : draft.unit).trim();
  return {
    type,
    amount: valueOf(fields.amount, draft.amount),
    maxAmount: valueOf(fields.maxAmount, draft.maxAmount),
    unit: fields.unit && unit !== "" ? unit : null,
    minHours: hours?.status === "read" ? hours.value : null,
    mrp: valueOf(fields.mrp, draft.mrp),
  };
}
