"use client";

import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { isolated } from "../catalog-text";
import { AttributesGroup } from "./AttributesGroup";
import { BatchesGroup } from "./BatchesGroup";
import type { PartProps } from "./form-parts";
import { LeafPicker } from "./LeafPicker";
import { closedReasonOf, kindOf } from "./offer-draft";
import { KindGroup, MoreGroup, NamesGroup, StockGroup } from "./OfferGroups";
import { PriceGroup } from "./PriceGroup";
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
        <>
          <PriceGroup {...props} />
          <StockGroup {...props} />
          <BatchesGroup {...props} />
          <AttributesGroup {...props} />
          <NamesGroup {...props} />
          <MoreGroup {...props} {...props.validity} />
        </>
      )}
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
