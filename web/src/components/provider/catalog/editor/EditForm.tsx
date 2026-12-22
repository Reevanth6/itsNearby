"use client";

import type { ReactNode } from "react";
import { tp } from "@/lib/copy-provider";
import { DetailsGroup } from "./AttributesGroup";
import { BatchesGroup } from "./BatchesGroup";
import { attributeEntries, ValueList } from "./EditParts";
import { canConfirmOf, FlagLine, flagIdOf, StampLine, type StampContext } from "./EditStamps";
import { Group } from "./fields";
import type { PartProps } from "./form-parts";
import { SERVICE, kindOf } from "./offer-draft";
import { groupOfField, isSameGroup, type EditGroup } from "./offer-edit";
import { DescriptionGroup, MoreGroup, NameGroup, StockGroup } from "./OfferGroups";
import { PriceGroup } from "./PriceGroup";

// The edit form (ST-053 slice e3a; design §43.11 items 4, 7 and 10; E3-UX2, E3-UX3, E3-UX8): one
// fieldset per body group in create's order, each stamped group with its freshness and "Still
// correct", each flagged one with what changed elsewhere. A service's description, details and
// batches sit in one "Service details" fieldset, confirmed together (AC-e9b). What makes it this
// product is text in e3a (D-E3 size): "add it as new" lists a different one.

type Props = StampContext & {
  problems: ReadonlyMap<string, string>;
  isServiceArea: boolean;
};

export function EditForm(props: Props) {
  const { locale, edit, model } = props;
  const { base, draft, flags } = model;
  const kind = kindOf(base.category, draft);
  const isChanged = (group: EditGroup) => !isSameGroup(group, draft, base.held, base.category);
  const parts: PartProps = {
    locale,
    draft,
    category: base.category,
    kind,
    problems: props.problems,
    isLocked: edit.isLocked,
    isServiceArea: props.isServiceArea,
    update: edit.update,
    edit: {
      headerOf: (group) => <Header {...props} group={group} isChanged={isChanged(group)} />,
      flagIdOf: (field) => {
        const group = groupOfField(field);
        return group !== null && flags.get(group) === "kept" ? flagIdOf(group) : undefined;
      },
    },
  };
  const dropped =
    base.dropped > 0 ? (
      <p className="offer-hint">
        {tp(locale, "wp.offer.edit.attrsDropped", { count: base.dropped })}
      </p>
    ) : undefined;
  const isService = kind === SERVICE;
  return (
    <form noValidate onSubmit={(event) => event.preventDefault()}>
      <PriceGroup {...parts} />
      {isService ? (
        <ServiceDetails {...props} isChanged={isChanged}>
          <DescriptionGroup {...parts} />
          <DetailsGroup {...parts} note={dropped} />
          <BatchesGroup {...parts} />
        </ServiceDetails>
      ) : (
        <StockGroup {...parts} />
      )}
      <NameGroup {...parts} />
      {!isService && <DescriptionGroup {...parts} />}
      <IdentityText {...props} />
      {!isService && <DetailsGroup {...parts} note={dropped} />}
      <MoreGroup {...parts} {...edit.validity} />
    </form>
  );
}

function Header(props: Props & { group: EditGroup; isChanged: boolean }) {
  const { group, model } = props;
  const stock = model.base.offer.stock;
  return (
    <>
      {group === "price" && (
        <StampLine
          {...props}
          part="price"
          stamp={model.base.offer.price}
          canConfirm={canConfirmOf("price", props)}
        />
      )}
      {group === "stock" && stock !== null && (
        <StampLine
          {...props}
          part="stock"
          stamp={stock}
          canConfirm={canConfirmOf("stock", props)}
        />
      )}
      <FlagLine {...props} group={group} />
    </>
  );
}

/** AC-e9b, E3-UX2: the three groups that restate a service's details, under its one stamp. */
function ServiceDetails(
  props: Props & { isChanged: (group: EditGroup) => boolean; children: ReactNode },
) {
  const { locale, model } = props;
  const stamp = model.base.offer.serviceDetails;
  // E3-UX-B1: details the category no longer asks for go with every save (D-E3-1), and so
  // restate the service's details: the stamp says so, and "Still correct" isn't offered.
  const isChanged =
    model.base.isDetailsForced ||
    (["description", "details", "batches"] as const).some(props.isChanged);
  return (
    <Group legend={tp(locale, "wp.catalog.details")}>
      {stamp !== null && (
        <StampLine
          {...props}
          part="details"
          stamp={stamp}
          isChanged={isChanged}
          canConfirm={canConfirmOf("details", props)}
        />
      )}
      <p className="offer-hint">{tp(locale, "wp.offer.edit.serviceDetails.together")}</p>
      {props.children}
    </Group>
  );
}

/** e3a: identity is text, and a different product is added as new (D-E3 size, E3-UX6). */
export function IdentityText(props: StampContext & { isReadOnly?: boolean }) {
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
      {props.isReadOnly !== true && (
        <p className="offer-hint">
          {tp(
            locale,
            isService ? "wp.offer.edit.identityFixedService" : "wp.offer.edit.identityFixed",
          )}
        </p>
      )}
    </Group>
  );
}
