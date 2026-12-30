"use client";

import { FieldError } from "@/components/FieldError";
import { tpAs } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import { STOCK_CHOICES } from "@/lib/offers-api";
import { stockWords } from "../catalog-text";
import { IdentityAttributes } from "./AttributesGroup";
import { Group, idsOf, RadioGroup, SelectField, TextField } from "./fields";
import { frameOf, type PartProps } from "./form-parts";
import { TEXT_RULES } from "./offer-checks";
import { longDateText } from "./offer-dates";
import { PRODUCT, SERVICE, takesBrand, takesStock, type OfferKind } from "./offer-draft";

// The offer form's simpler groups (ST-053 slice e2; design §41.10 "The form", D-E2-3, D-E2-8,
// E2-UX4, E2-UX9; S-74, S-78, S-79): a MIXED category's kind, the stock, the names and
// descriptions, and "More" (the SKU and "valid until"). Every public text's hint says no phone
// numbers, emails or links.

/** A MIXED category's choice; a category of one kind takes its own. */
export function KindGroup(props: PartProps) {
  const { locale, category, draft, update } = props;
  if (category.kind !== "MIXED") return null;
  const options = ([PRODUCT, SERVICE] as const).map((value) => ({
    value,
    label: tp(locale, `wp.offer.kind.${value}`),
  }));
  return (
    <RadioGroup
      {...frameOf(props, "newItem.kind", "wp.offer.kind.legend", {
        hint: "wp.offer.kind.hint",
        isRequired: true,
      })}
      options={options}
      value={draft.kind ?? ""}
      onChange={(value) => update({ kind: value as OfferKind })}
    />
  );
}

/** AC-e7: a tracked product's stock, needed to publish; an untracked one says so (E2-UX4). */
export function StockGroup(props: PartProps) {
  const { locale, category, kind, draft, update } = props;
  if (kind !== PRODUCT) return null;
  if (!takesStock(category, kind))
    return <p className="offer-hint">{tp(locale, "wp.offer.stock.notTracked")}</p>;
  const options = STOCK_CHOICES.map((value) => ({
    value,
    label: stockWords(locale, value),
  }));
  return (
    <Group legend={tp(locale, "wp.offer.stock.legend")} header={props.edit?.headerOf("stock")}>
      <SelectField
        {...frameOf(props, "stockStatus", "wp.offer.stock.status", {
          // On edit the stock's stamp says what a save confirms (E3-UX3).
          hint: props.edit === undefined ? "wp.offer.stock.hint" : "wp.offer.edit.stock.hint",
        })}
        options={options}
        empty={tp(locale, "wp.offer.stock.choose")}
        value={draft.stockStatus}
        onChange={(value) => update({ stockStatus: value })}
      />
      <TextField
        {...frameOf(props, "stockQuantity", "wp.offer.stock.quantity", {
          hint: "wp.offer.stock.quantityHint",
        })}
        value={draft.stockQuantity}
        onChange={(value) => update({ stockQuantity: value })}
        inputMode="numeric"
      />
    </Group>
  );
}

/** The names customers see; on edit `titleOverride*` (D-E3-4). */
export function NameGroup(props: PartProps) {
  const { locale, draft, update } = props;
  return (
    <Group legend={tp(locale, "wp.offer.edit.names.legend")} header={props.edit?.headerOf("names")}>
      <TextField
        {...frameOf(props, "newItem.name", "wp.offer.name", {
          hint: ["wp.offer.nameHint", "wp.offer.hint.noContacts"],
          isRequired: true,
        })}
        value={draft.name}
        onChange={(value) => update({ name: value })}
        counterMax={TEXT_RULES.name.maximum}
      />
      <TextField
        {...frameOf(props, "newItem.nameKn", "wp.offer.nameKn", {
          hint: ["wp.offer.nameKnHint", "wp.offer.hint.noContacts"],
        })}
        value={draft.nameKn}
        onChange={(value) => update({ nameKn: value })}
        counterMax={TEXT_RULES.nameKn.maximum}
      />
    </Group>
  );
}

/** S-79: a service-area business is told not to give its home address. */
export function DescriptionGroup(props: PartProps) {
  const { locale, draft, update } = props;
  const hint = props.isServiceArea
    ? (["wp.offer.hint.noContactsDescription", "wp.offer.hint.homeAddress"] as const)
    : (["wp.offer.hint.noContactsDescription"] as const);
  return (
    <Group
      legend={tp(locale, "wp.offer.edit.description.legend")}
      header={props.edit?.headerOf("description")}
    >
      <TextField
        {...frameOf(props, "description", "wp.offer.description", { hint })}
        value={draft.description}
        onChange={(value) => update({ description: value })}
        counterMax={TEXT_RULES.description.maximum}
        isMultiline
      />
      <TextField
        {...frameOf(props, "descriptionKn", "wp.offer.descriptionKn", { hint })}
        value={draft.descriptionKn}
        onChange={(value) => update({ descriptionKn: value })}
        counterMax={TEXT_RULES.descriptionKn.maximum}
        isMultiline
      />
    </Group>
  );
}

export const IDENTITY_HINT_ID = "edit-identity-hint";

/**
 * What makes it this product: the brand, the model and the identity details; nothing where the
 * category has none of them (DEC-112). On edit the name decides nothing, so the hint leaves it
 * out, and is always shown (E3-UX6 a, b).
 */
export function IdentityGroup(props: PartProps) {
  const { locale, draft, update, category, kind, words, edit } = props;
  const hasBrand = edit === undefined ? takesBrand(category, kind) : edit.hasBrand;
  if (!hasBrand && !category.attributes.some((attribute) => attribute.isIdentity)) return null;
  return (
    <Group
      legend={tpAs(locale, words, "wp.offer.attrs.identity")}
      header={edit?.headerOf("identity")}
    >
      <p className="offer-hint" id={edit === undefined ? undefined : IDENTITY_HINT_ID}>
        {tpAs(
          locale,
          words,
          edit === undefined ? "wp.offer.attrs.identityHint" : "wp.offer.edit.identityHint",
        )}
      </p>
      {hasBrand && (
        <>
          <TextField
            {...frameOf(props, "newItem.brand", "wp.offer.brand", {
              hint: "wp.offer.hint.noContacts",
            })}
            value={draft.brand}
            onChange={(value) => update({ brand: value })}
          />
          <TextField
            {...frameOf(props, "newItem.model", "wp.offer.model", {
              hint: "wp.offer.hint.noContacts",
            })}
            value={draft.model}
            onChange={(value) => update({ model: value })}
          />
        </>
      )}
      <IdentityAttributes {...props} />
    </Group>
  );
}

/** The SKU (S-78: never shown to customers) and "valid until", today to `lastDay` in IST. */
export function MoreGroup(props: PartProps & { firstDay: string; lastDay: string }) {
  const { locale, draft, update } = props;
  const until = frameOf(props, "validUntil", "wp.offer.validUntil", {
    hint: "wp.offer.validUntilHint",
  });
  const endedOn = props.edit?.endedOn ?? null;
  return (
    <Group
      legend={tp(locale, "wp.offer.more.legend")}
      header={
        props.edit !== undefined && (
          <>
            {props.edit.headerOf("sku")}
            {props.edit.headerOf("validUntil")}
          </>
        )
      }
    >
      <TextField
        {...frameOf(props, "sku", "wp.offer.sku", { hint: "wp.offer.skuHint" })}
        value={draft.sku}
        onChange={(value) => update({ sku: value })}
      />
      <p className="offer-field">
        <label htmlFor={until.id}>{until.label}</label>
        <input
          id={until.id}
          type="date"
          min={props.firstDay}
          max={props.lastDay}
          value={draft.validUntil}
          disabled={props.isLocked}
          aria-invalid={until.problem !== null}
          aria-describedby={idsOf(
            `${until.id}-hint`,
            endedOn === null ? undefined : `${until.id}-ended`,
            until.problem === null ? undefined : `${until.id}-error`,
            until.alsoDescribedBy,
          )}
          onChange={(event) => update({ validUntil: event.target.value })}
        />
        <span id={`${until.id}-hint`} className="offer-hint">
          {until.hint}
        </span>
        {endedOn !== null && (
          <span id={`${until.id}-ended`} className="offer-hint">
            {tp(locale, "wp.offer.edit.validUntil.ended", { date: endedOn })}
          </span>
        )}
        <FieldError id={`${until.id}-error`}>{until.problem}</FieldError>
        {draft.validUntil >= props.firstDay && until.problem === null && (
          <span className="offer-hint">
            {tp(locale, "wp.offer.validUntilChosen", {
              date: longDateText(locale, draft.validUntil),
            })}
          </span>
        )}
      </p>
    </Group>
  );
}
