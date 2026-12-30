"use client";

import { useEffect, useRef, type ReactNode } from "react";
import { IsolatedList, PriceLine } from "@/components/PriceLine";
import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import { dayName } from "@/lib/hours-text";
import type { Locale } from "@/lib/i18n";
import type { AttributeDefinition, OfferCategory } from "@/lib/offer-category";
import { offerPriceText } from "@/lib/offer-price";
import type { ProviderOffer } from "@/lib/offers-api";
import { isolated, priceInputOf, stockWords } from "../catalog-text";
import { focusInput } from "./ErrorSummary";
import { isoDayOf } from "./offer-batches";
import { longDateText } from "./offer-dates";
import { SERVICE, type OfferDraft } from "./offer-draft";
import { drawsBrand, type EditGroup, type Flag } from "./offer-edit";
import { attributeInputId, batchInputId, fieldIdOf } from "./offer-errors";
import { withoutOptional } from "./offer-labels";
import type { Cause, Model, Notice } from "./useOfferEdit";

// The edit page's own pieces (ST-053 slice e3a; design §43.11 items 3, 7, 8 and 13; E3-UX2,
// E3-UX4, E3-UX5, E3-UX12, E3-UX13; S-109): each group's name, the kind and the category as text,
// values drawn as a list of label and value, what changed elsewhere, and a re-read with no answer.
// Every provider or Taxonomy text is isolated.

const GROUP_NAMES = {
  price: "wp.offer.price.legend",
  stock: "wp.offer.stock.legend",
  names: "wp.offer.edit.names.legend",
  description: "wp.offer.edit.description.legend",
  identity: "wp.offer.attrs.identity",
  details: "wp.offer.attrs.legend",
  batches: "wp.offer.batches.legend",
  sku: "wp.offer.sku",
  validUntil: "wp.offer.validUntil",
} as const satisfies Record<EditGroup, string>;

/** A group's name as its legend says it; a service's identity is "What makes it this service". */
export function groupNameOf(group: EditGroup, locale: Locale, words: BusinessKind): string {
  return withoutOptional(tpAs(locale, words, GROUP_NAMES[group]), locale);
}

/** The input a group's entry in the summary focuses: its first field drawn (E3-UX4 a). */
export function firstInputOf(group: EditGroup, { base, draft }: Pick<Model, "base" | "draft">) {
  const firstAttribute = (isIdentity: boolean) => {
    const index = base.category.attributes.findIndex((item) => item.isIdentity === isIdentity);
    return index < 0 ? null : attributeInputId(index);
  };
  switch (group) {
    case "price":
      return fieldIdOf("priceType");
    case "stock":
      return fieldIdOf("stockStatus");
    case "names":
      return fieldIdOf("newItem.name");
    case "identity":
      return drawsBrand(base, draft) ? fieldIdOf("newItem.brand") : firstAttribute(true);
    case "details":
      return firstAttribute(false);
    case "batches":
      return draft.batches.length === 0 ? null : batchInputId(0, "days");
    default:
      return fieldIdOf(group);
  }
}

/** `text` with `{place}` replaced by `children`, never joined into the words (S-87). */
export function Placed(props: { text: string; place: string; children: ReactNode }) {
  const marker = `{${props.place}}`;
  const at = props.text.indexOf(marker);
  return (
    <>
      {props.text.slice(0, at)}
      {props.children}
      {props.text.slice(at + marker.length)}
    </>
  );
}

/** E3-UX13: the kind and the category as text; neither is changed on edit (D-E1). */
export function FixedFacts({ offer, category, words, locale }: FactsProps) {
  const kind = tpAs(
    locale,
    words,
    offer.kind === SERVICE ? "wp.catalog.kind.SERVICE" : "wp.catalog.kind.PRODUCT",
  );
  return (
    <>
      <p>{tp(locale, "wp.offer.kind.is", { kind })}</p>
      {category !== null && (
        <p>
          {/* S-109: each name of the path in its own <bdi>, the separator outside. */}
          <Placed text={tp(locale, "wp.offer.category.chosen")} place="path">
            <IsolatedList texts={category.path} separator=" › " />
          </Placed>
        </p>
      )}
    </>
  );
}

type FactsProps = {
  offer: ProviderOffer;
  category: OfferCategory | null;
  words: BusinessKind;
  locale: Locale;
};

export type Entry = { label: string; value: ReactNode };

/** E3-UX5: values as text, each under its label; an empty one says so. */
export function ValueList({ entries, locale }: { entries: readonly Entry[]; locale: Locale }) {
  return (
    <dl className="offer-values">
      {entries.map((entry, index) => (
        <div key={index}>
          <dt>
            <bdi>{entry.label}</bdi>
          </dt>
          <dd>{entry.value ?? tp(locale, "wp.offer.edit.notSaid")}</dd>
        </div>
      ))}
    </dl>
  );
}

/**
 * A typed text as a value: isolated, or nothing. A name or description is in its field's language
 * (E3-UX-B7), so a screen reader reads it in that voice; a brand, model or SKU has none.
 */
export const textValue = (text: string, lang?: Locale): ReactNode =>
  text.trim() === "" ? null : (
    <bdi dir="auto" lang={lang}>
      {text}
    </bdi>
  );

const label = (locale: Locale, key: Parameters<typeof tp>[1]) =>
  withoutOptional(tp(locale, key), locale);

/** The price as customers read it, with its notes. */
export function priceValue(offer: ProviderOffer, locale: Locale): ReactNode {
  const words = offerPriceText(locale, priceInputOf(offer, locale));
  return (
    <>
      <PriceLine parts={words.parts} />
      {words.notes.map((note) => ` ${note}`)}
    </>
  );
}

export function priceEntries(offer: ProviderOffer, locale: Locale): Entry[] {
  return [{ label: label(locale, "wp.offer.price.legend"), value: priceValue(offer, locale) }];
}

export function stockEntries(offer: ProviderOffer, locale: Locale): Entry[] {
  const stock = offer.stock;
  if (stock === null) return [];
  return [
    { label: label(locale, "wp.offer.stock.status"), value: stockWords(locale, stock.status) },
    {
      label: label(locale, "wp.offer.stock.quantity"),
      value: stock.quantity === null ? null : String(stock.quantity),
    },
  ];
}

export function nameEntries(draft: OfferDraft, locale: Locale): Entry[] {
  return [
    { label: label(locale, "wp.offer.name"), value: textValue(draft.name, "en") },
    { label: label(locale, "wp.offer.nameKn"), value: textValue(draft.nameKn, "kn") },
  ];
}

export function descriptionEntries(draft: OfferDraft, locale: Locale): Entry[] {
  return [
    { label: label(locale, "wp.offer.description"), value: textValue(draft.description, "en") },
    { label: label(locale, "wp.offer.descriptionKn"), value: textValue(draft.descriptionKn, "kn") },
  ];
}

export function brandEntries(draft: OfferDraft, locale: Locale): Entry[] {
  return [
    { label: label(locale, "wp.offer.brand"), value: textValue(draft.brand) },
    { label: label(locale, "wp.offer.model"), value: textValue(draft.model) },
  ];
}

/** The details that make it this product, or the other details. */
export function attributeEntries(
  draft: OfferDraft,
  category: OfferCategory,
  locale: Locale,
  isIdentity: boolean,
): Entry[] {
  return category.attributes
    .filter((attribute) => attribute.isIdentity === isIdentity)
    .map((attribute) => ({
      label: attribute.label,
      value: attributeValue(attribute, draft.attributes.get(attribute.key) ?? "", locale),
    }));
}

function attributeValue(attribute: AttributeDefinition, value: string, locale: Locale): ReactNode {
  if (value === "") return null;
  if (attribute.kind === "BOOLEAN")
    return tp(locale, value === "true" ? "wp.offer.attr.yes" : "wp.offer.attr.no");
  const choice = attribute.choices.find((item) => item.value === value);
  const text = choice?.label ?? value;
  return attribute.unit === null ? (
    <bdi>{text}</bdi>
  ) : (
    tp(locale, "wp.offer.edit.valueWithUnit", {
      value: isolated(text),
      unit: isolated(attribute.unit),
    })
  );
}

export function batchEntries(draft: OfferDraft, locale: Locale): Entry[] {
  return draft.batches.map((batch, index) => ({
    label: tp(locale, "wp.offer.batch.legend", { n: index + 1 }),
    value: `${daysText(batch.days, locale)} · ${batch.startTime}–${batch.endTime}`,
  }));
}

const daysText = (days: readonly string[], locale: Locale) =>
  days.map((day) => dayName(locale, isoDayOf(day))).join(", ");

export function moreEntries(draft: OfferDraft, words: BusinessKind, locale: Locale): Entry[] {
  return [
    { label: groupNameOf("sku", locale, words), value: textValue(draft.sku) },
    {
      label: label(locale, "wp.offer.validUntil"),
      value: draft.validUntil === "" ? null : longDateText(locale, draft.validUntil),
    },
  ];
}

/** "Saved now: ₹2,599" for a flagged price or stock (E3-UX4 c). */
export function savedNowOf(group: EditGroup, offer: ProviderOffer, locale: Locale): ReactNode {
  if (group !== "price" && group !== "stock") return null;
  const value =
    group === "price" ? priceValue(offer, locale) : stockWords(locale, offer.stock?.status ?? null);
  return (
    <p>
      <Placed text={tp(locale, "wp.offer.edit.flag.savedNow")} place="value">
        {value}
      </Placed>
    </p>
  );
}

const flagWords: Readonly<
  Record<
    Flag,
    | "wp.offer.edit.conflict.kept"
    | "wp.offer.edit.conflict.updated"
    | "wp.offer.edit.conflict.landed"
  >
> = {
  kept: "wp.offer.edit.conflict.kept",
  updated: "wp.offer.edit.conflict.updated",
  landed: "wp.offer.edit.conflict.landed",
};

type ConflictProps = {
  locale: Locale;
  how: "conflict" | "lost";
  flags: ReadonlyMap<EditGroup, Flag>;
  shownAt: number;
  inputOf: (group: EditGroup) => string | null;
  /** S-111: the PATCH landed but the publish didn't, so the heading's line says so. */
  isSavedNotPublished: boolean;
  /** E3b-UX-m2: a group is named as its legend names it. */
  words: BusinessKind;
};

/**
 * E3-UX4, S-106: what changed elsewhere, by group name and never by value, focused when shown;
 * each entry focuses its group's first field.
 */
export function ConflictSummary(props: ConflictProps) {
  const { locale } = props;
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    box.current?.focus();
  }, [props.shownAt]);
  const title =
    props.how === "lost" ? "wp.offer.edit.conflict.titleLost" : "wp.offer.edit.conflict.title";
  return (
    <div
      ref={box}
      tabIndex={-1}
      role="group"
      className="offer-summary"
      aria-labelledby="edit-conflict-title"
    >
      <h2 id="edit-conflict-title">{tp(locale, title)}</h2>
      {props.isSavedNotPublished && <p>{tp(locale, "wp.offer.edit.savedNotPublishedYet")}</p>}
      {props.flags.size > 0 && (
        <ul>
          {[...props.flags].map(([group, flag]) => {
            const words = tp(locale, flagWords[flag], {
              group: isolated(groupNameOf(group, locale, props.words)),
            });
            const inputId = props.inputOf(group);
            return (
              <li key={group}>
                {inputId === null ? (
                  words
                ) : (
                  <button
                    type="button"
                    className="offer-summary-link"
                    onClick={() => focusInput(inputId)}
                  >
                    {words}
                  </button>
                )}
              </li>
            );
          })}
        </ul>
      )}
      <p>{tp(locale, "wp.offer.edit.conflict.footer")}</p>
    </div>
  );
}

/** E3-UX12: the re-read had no answer; the form is held and Try again reads again. */
export function HeldNotice(props: { locale: Locale; cause: Cause; onTryAgain: () => void }) {
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    box.current?.focus();
  }, []);
  const isLost = "how" in props.cause && props.cause.how === "lost";
  return (
    <div ref={box} tabIndex={-1} role="alert" className="offer-unknown">
      <h2>{tp(props.locale, "wp.offer.edit.reread.title")}</h2>
      <p>
        {tp(
          props.locale,
          isLost ? "wp.offer.edit.reread.bodyLost" : "wp.offer.edit.reread.body412",
        )}
      </p>
      <button type="button" onClick={props.onTryAgain}>
        {tp(props.locale, "wp.common.retry")}
      </button>
    </div>
  );
}

/** The key of a lock found during an edit (E3-UX5 d). */
export function lockedKeyOf(notice: Notice) {
  if (notice.kind !== "locked") return null;
  switch (notice.reason) {
    case "suspended":
      return "wp.offer.edit.suspendedNow" as const;
    case "not-allowed":
      return "wp.suspended.now" as const;
    case "unmanaged":
      return "wp.catalog.refused.unmanaged" as const;
    default:
      return "wp.offer.edit.readOnly.category" as const;
  }
}
