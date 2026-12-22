"use client";

import { tp } from "@/lib/copy-provider";
import type { AttributeDefinition } from "@/lib/offer-category";
import { Group, RadioGroup, SelectField, TextField, type FieldFrame } from "./fields";
import type { PartProps } from "./form-parts";
import { attributeField } from "./offer-checks";
import { SERVICE } from "./offer-draft";
import { attributeInputId } from "./offer-errors";
import { isolated } from "../catalog-text";

// The category's details (ST-053 slice e2; design §41.10 "The category read", D-E2-9, S-90, S-95):
// the identity ones under "What makes it this product", the others under "Details". Inputs are
// id'd by index and values kept by key in a Map; labels, units and choices are drawn as text, the
// unit apart from its box. Details this page can't draw yet are counted, not hidden.

export function AttributesGroup(props: PartProps) {
  const { locale, category, kind } = props;
  const indexed = category.attributes.map((attribute, index) => ({ attribute, index }));
  const identity = indexed.filter((entry) => entry.attribute.isIdentity);
  const others = indexed.filter((entry) => !entry.attribute.isIdentity);
  return (
    <>
      {identity.length > 0 && (
        <Group
          legend={tp(
            locale,
            kind === SERVICE ? "wp.offer.attrs.identityService" : "wp.offer.attrs.identity",
          )}
        >
          <p className="offer-hint">{tp(locale, "wp.offer.attrs.identityHint")}</p>
          {identity.map((entry) => (
            <Attribute key={entry.index} {...entry} parts={props} />
          ))}
        </Group>
      )}
      {(others.length > 0 || category.skipped > 0) && (
        <Group legend={tp(locale, "wp.offer.attrs.legend")}>
          {others.map((entry) => (
            <Attribute key={entry.index} {...entry} parts={props} />
          ))}
          {category.skipped > 0 && (
            <p className="offer-hint">
              {tp(locale, "wp.offer.category.attrSkipped", { count: category.skipped })}
            </p>
          )}
        </Group>
      )}
    </>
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
