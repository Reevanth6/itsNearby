"use client";

import type { ReactNode } from "react";
import { tp } from "@/lib/copy-provider";
import type { AttributeDefinition } from "@/lib/offer-category";
import { isRentalCategory, isRentalTerm } from "@/lib/rental";
import { isStayFact } from "@/lib/stay";
import { Group, RadioGroup, SelectField, TextField, type FieldFrame } from "./fields";
import type { PartProps } from "./form-parts";
import { attributeField } from "./offer-checks";
import { attributeInputId } from "./offer-errors";
import { isolated } from "../catalog-text";

// The category's details (ST-053 slice e2; design §41.10 "The category read", D-E2-9, S-90, S-95):
// the identity ones under "What makes it this product" (with the brand and model, `IdentityGroup`),
// the others under "Details". Inputs are id'd by index and values kept by key in a Map; labels,
// units and choices are drawn as text, the unit apart from its box. Details this page can't draw
// yet are counted, not hidden.

type Indexed = { attribute: AttributeDefinition; index: number };

const indexedOf = (props: PartProps, isIdentity: boolean): Indexed[] =>
  props.category.attributes
    .map((attribute, index) => ({ attribute, index }))
    .filter((entry) => entry.attribute.isIdentity === isIdentity);

/** The identity details' inputs, inside the identity group. */
export function IdentityAttributes(props: PartProps) {
  return indexedOf(props, true).map((entry) => (
    <Attribute key={entry.index} {...entry} parts={props} />
  ));
}

/**
 * The details that aren't identity, and how many the page can't draw. A rental's terms are drawn by
 * `RentalGroups`, and a room's facts by `StayGroups`; a rental's first group then has the details'
 * header.
 */
export function DetailsGroup(props: PartProps & { note?: ReactNode }) {
  const { locale, category } = props;
  const isRental = isRentalCategory(category);
  const others = indexedOf(props, false).filter(
    ({ attribute }) => !(isRental && (isRentalTerm(attribute.key) || isStayFact(attribute.key))),
  );
  const header = isRental ? undefined : props.edit?.headerOf("details");
  if (others.length === 0 && category.skipped === 0 && props.note === undefined) return null;
  return (
    <Group legend={tp(locale, "wp.offer.attrs.legend")} header={header}>
      {others.map((entry) => (
        <Attribute key={entry.index} {...entry} parts={props} />
      ))}
      {category.skipped > 0 && (
        <p className="offer-hint">
          {tp(locale, "wp.offer.category.attrSkipped", { count: category.skipped })}
        </p>
      )}
      {props.note}
    </Group>
  );
}

type AttributeProps = { attribute: AttributeDefinition; index: number; parts: PartProps };

function Attribute({ attribute, index, parts }: AttributeProps) {
  const { locale, draft, update } = parts;
  const value = draft.attributes.get(attribute.key) ?? "";
  const onChange = (next: string) =>
    update({ attributes: new Map([...draft.attributes, [attribute.key, next]]) });
  // B4: a number's unit is part of its label, so a reader hears it with the box.
  const label =
    attribute.unit === null
      ? attribute.label
      : tp(locale, "wp.offer.attr.withUnit", {
          label: isolated(attribute.label),
          unit: isolated(attribute.unit),
        });
  const frame: FieldFrame = {
    id: attributeInputId(index),
    locale,
    label,
    isRequired: attribute.isRequired,
    problem: parts.problems.get(attributeField(attribute)) ?? null,
    isLocked: parts.isLocked,
    alsoDescribedBy: parts.edit?.describedByOf(attributeField(attribute)),
  };
  switch (attribute.kind) {
    case "ENUM":
      return (
        <SelectField
          {...frame}
          options={attribute.choices.map((choice) => ({
            value: choice.value,
            label: choice.label ?? choice.value,
          }))}
          empty={tp(locale, "wp.offer.attr.choose")}
          value={value}
          onChange={onChange}
        />
      );
    case "BOOLEAN":
      return (
        <RadioGroup
          {...frame}
          options={[
            { value: "true", label: tp(locale, "wp.offer.attr.yes") },
            { value: "false", label: tp(locale, "wp.offer.attr.no") },
            // B12: "Not said" isn't an answer to a required detail.
            ...(attribute.isRequired
              ? []
              : [{ value: "", label: tp(locale, "wp.offer.attr.notSaid") }]),
          ]}
          value={value}
          onChange={onChange}
        />
      );
    case "TEXT":
      return (
        <TextField
          {...frame}
          hint={tp(locale, "wp.offer.attr.textHint")}
          value={value}
          onChange={onChange}
        />
      );
    default:
      return <NumberAttribute frame={frame} value={value} onChange={onChange} />;
  }
}

/** NUMBER and UNIT_NUMBER: the unit is the Taxonomy's text, in the label, never in the box. */
function NumberAttribute(props: {
  frame: FieldFrame;
  value: string;
  onChange: (value: string) => void;
}) {
  const { frame } = props;
  return (
    <TextField
      {...frame}
      hint={tp(frame.locale, "wp.offer.attr.numberHint")}
      value={props.value}
      onChange={props.onChange}
      inputMode="decimal"
    />
  );
}
