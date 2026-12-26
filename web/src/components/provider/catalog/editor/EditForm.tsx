"use client";

import type { ReactNode } from "react";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { EXPIRED, type ProviderOffer } from "@/lib/offers-api";
import { isRentalCategory } from "@/lib/rental";
import { isStayCategory } from "@/lib/stay";
import { DetailsGroup } from "./AttributesGroup";
import { BatchesGroup } from "./BatchesGroup";
import { DETAILS_GROUPS, groupOfField } from "./edit-fields";
import { canConfirmOf, FlagLine, flagIdOf, StampLine, type StampContext } from "./EditStamps";
import { Group, idsOf } from "./fields";
import type { PartProps } from "./form-parts";
import { longDateText } from "./offer-dates";
import { SERVICE, kindOf } from "./offer-draft";
import { indiaDayOf, isSameGroup, type EditGroup } from "./offer-edit";
import {
  DescriptionGroup,
  IDENTITY_HINT_ID,
  IdentityGroup,
  MoreGroup,
  NameGroup,
  StockGroup,
} from "./OfferGroups";
import { PriceGroup } from "./PriceGroup";
import { BringGroup, RentalTermsGroup, RentGroup } from "./RentalGroups";
import { IncludedGroup, RoomGroup } from "./StayGroups";

// The edit form (ST-053 slice e3a; design §43.11 items 4, 7 and 10; E3-UX2, E3-UX3, E3-UX8): one
// fieldset per body group in create's order, each stamped group with its freshness and "Still
// correct", each flagged one with what changed elsewhere. A service's description, details and
// batches sit in one "Service details" fieldset, confirmed together (AC-e9b). What makes it this
// product is edited since e3b (D-E3-3, E3-UX6), with the names sent beside it.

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
      describedByOf: (field) => {
        const group = groupOfField(field);
        const flag = group !== null && flags.get(group) === "kept" ? flagIdOf(group) : undefined;
        return idsOf(flag, group === "identity" ? IDENTITY_HINT_ID : undefined);
      },
      endedOn: endedOnOf(locale, base.offer),
    },
  };
  const dropped =
    base.dropped > 0 ? (
      <p className="offer-hint">
        {tp(locale, "wp.offer.edit.attrsDropped", { count: base.dropped })}
      </p>
    ) : undefined;
  const isService = kind === SERVICE;
  const isRental = isRentalCategory(base.category);
  const isStay = isStayCategory(base.category);
  // A room has no brand or model; one saved with them can still be corrected.
  const hasIdentity = !isStay || base.held.brand !== "" || base.held.model !== "";
  return (
    <form noValidate onSubmit={(event) => event.preventDefault()}>
      {isRental ? (
        <>
          <NameGroup {...parts} />
          <RentGroup {...parts} />
        </>
      ) : (
        <PriceGroup {...parts} />
      )}
      {isService ? (
        <ServiceDetails {...props} isChanged={isChanged}>
          {isRental && (
            <>
              <RoomGroup {...parts} />
              <RentalTermsGroup {...parts} />
              {isStay && <IncludedGroup {...parts} />}
              <BringGroup {...parts} />
            </>
          )}
          <DescriptionGroup {...parts} />
          <DetailsGroup {...parts} note={dropped} />
          <BatchesGroup {...parts} />
        </ServiceDetails>
      ) : (
        <StockGroup {...parts} />
      )}
      {!isRental && <NameGroup {...parts} />}
      {!isService && <DescriptionGroup {...parts} />}
      {hasIdentity && <IdentityGroup {...parts} />}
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

/**
 * E3-UX7 d: an ended offer's date says when it ended, in the date field, not as a problem until it
 * is saved.
 */
function endedOnOf(locale: Locale, offer: ProviderOffer): string | null {
  if (offer.status !== EXPIRED || offer.validUntil === null) return null;
  return longDateText(locale, indiaDayOf(offer.validUntil));
}

/** AC-e9b, E3-UX2: the three groups that restate a service's details, under its one stamp. */
function ServiceDetails(
  props: Props & { isChanged: (group: EditGroup) => boolean; children: ReactNode },
) {
  const { locale, model } = props;
  const stamp = model.base.offer.serviceDetails;
  // E3-UX-B1: details the category no longer asks for go with every save (D-E3-1), and so
  // restate the service's details: the stamp says so, and "Still correct" isn't offered. Its
  // identity restates them too (D-E3-11), though that group is drawn apart from this one.
  const isChanged = model.base.isDetailsForced || DETAILS_GROUPS.some(props.isChanged);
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
