"use client";

import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { isRentalCategory } from "@/lib/rental";
import { isStayCategory } from "@/lib/stay";
import { isolated } from "../catalog-text";
import { DetailsGroup } from "./AttributesGroup";
import { BatchesGroup } from "./BatchesGroup";
import type { PartProps } from "./form-parts";
import { LeafPicker } from "./LeafPicker";
import { SERVICE, closedReasonOf, kindOf } from "./offer-draft";
import {
  DescriptionGroup,
  IdentityGroup,
  KindGroup,
  MoreGroup,
  NameGroup,
  StockGroup,
} from "./OfferGroups";
import { PriceGroup } from "./PriceGroup";
import { BringGroup, RentGroup } from "./RentalGroups";
import { IncludedGroup, RoomGroup } from "./StayGroups";
import type { OfferEditor } from "./useOfferEditor";

// The offer form (ST-053 slice e2; SCR-WP-10; design §41.10): the category first; once it reads,
// why it takes nothing if it doesn't, else the groups it takes. A change of category says in one
// status line what it cleared (E2-UX2).

type Props = {
  locale: Locale;
  editor: OfferEditor;
  ownCategoryIds: readonly string[];
  problems: ReadonlyMap<string, string>;
  isLocked: boolean;
  isServiceArea: boolean;
};

export function OfferForm({
  locale,
  editor,
  ownCategoryIds,
  problems,
  isLocked,
  isServiceArea,
}: Props) {
  const { category, categoryRead } = editor;
  const pickerError =
    problems.get("newItem.categoryId") ??
    (categoryRead?.status === "gone" ? tp(locale, "wp.offer.category.gone") : null);
  return (
    <form noValidate onSubmit={(event) => event.preventDefault()}>
      <LeafPicker
        ownCategoryIds={ownCategoryIds}
        chosenPath={category?.path ?? null}
        error={pickerError}
        isLocked={isLocked}
        onChoose={(row) => editor.chooseCategory(row.id)}
      />
      <p role="status">{clearedLine(locale, editor.cleared)}</p>
      {categoryRead?.status === "unavailable" && (
        <div role="alert">
          <p>{tp(locale, "wp.offer.category.readFailed")}</p>
          <button type="button" onClick={editor.readCategoryAgain}>
            {tp(locale, "wp.common.retry")}
          </button>
        </div>
      )}
      {category !== null && (
        <Groups
          locale={locale}
          draft={editor.draft}
          category={category}
          kind={kindOf(category, editor.draft)}
          problems={problems}
          isLocked={isLocked}
          isServiceArea={isServiceArea}
          update={editor.update}
          validity={editor.validity}
        />
      )}
    </form>
  );
}

function Groups(props: PartProps & { validity: { firstDay: string; lastDay: string } }) {
  const reason = closedReasonOf(props.category, props.kind);
  return (
    <>
      <KindGroup {...props} />
      {reason !== null ? (
        <p role="alert">{tp(props.locale, `wp.offer.category.${reason}`)}</p>
      ) : (
        <BodyGroups {...props} />
      )}
    </>
  );
}

/**
 * One fieldset per body group, in the order the edit page draws them too (E3-UX2): a service's
 * description, details and batches together after its price, a product's stock after its price. A
 * rental starts with its name, then the rent and what to bring (ST-110); a room type with the room,
 * and what the rent includes after it (ST-114).
 */
function BodyGroups(props: PartProps & { validity: { firstDay: string; lastDay: string } }) {
  const isService = props.kind === SERVICE;
  const isRental = isRentalCategory(props.category);
  return (
    <>
      {isRental ? (
        <>
          <RoomGroup {...props} />
          <NameGroup {...props} />
          <RentGroup {...props} />
          {isStayCategory(props.category) && <IncludedGroup {...props} />}
          <BringGroup {...props} />
        </>
      ) : (
        <PriceGroup {...props} />
      )}
      {isService ? (
        <>
          <DescriptionGroup {...props} />
          <DetailsGroup {...props} />
          <BatchesGroup {...props} />
        </>
      ) : (
        <StockGroup {...props} />
      )}
      {!isRental && <NameGroup {...props} />}
      {!isService && <DescriptionGroup {...props} />}
      {/* A room has no brand or model: its category clears them (`withCategory`). */}
      {!isStayCategory(props.category) && <IdentityGroup {...props} />}
      {!isService && <DetailsGroup {...props} />}
      <MoreGroup {...props} {...props.validity} />
    </>
  );
}

/** "Changed to {category}. These no longer apply and were cleared: MRP, stock." */
function clearedLine(locale: Locale, cleared: OfferEditor["cleared"]): string {
  if (cleared === null) return "";
  const parts = cleared.parts.map((part) =>
    tp(locale, `wp.offer.cleared.${part}`, { count: cleared.detailsCount }),
  );
  return tp(locale, "wp.offer.category.cleared", {
    category: isolated(cleared.categoryName),
    fields: new Intl.ListFormat(locale === "kn" ? "kn-IN" : "en-IN", {
      type: "conjunction",
    }).format(parts),
  });
}
