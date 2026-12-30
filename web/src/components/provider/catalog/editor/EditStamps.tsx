"use client";

import { useEffect } from "react";
import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { OfferStamp } from "@/lib/offers-api";
import type { CardActions } from "../catalog-access";
import type { ConfirmPart } from "../catalog-writes";
import { Freshness } from "../Stamp";
import { groupNameOf, savedNowOf } from "./EditParts";
import type { EditGroup } from "./offer-edit";
import type { Model, OfferEdit } from "./useOfferEdit";

// A stamped group's freshness and "Still correct", and a flagged group's "changed elsewhere"
// (ST-053 slice e3a; design §43.11 items 10 and 13; E3-UX3, E3-UX4, S-105, S-106). "Still correct"
// shows when the stamp isn't fresh, the group is unchanged and the person may confirm; a changed
// group says what saving confirms instead. After a confirm, focus goes to the stamp line.

/** "Saving confirms only what you changed": named by every Save and "Still correct". */
export const CONFIRMS_ONLY_ID = "edit-confirms-only";

export const stampIdOf = (part: ConfirmPart) => `edit-stamp-${part}`;
export const flagIdOf = (group: EditGroup) => `edit-flag-${group}`;

const STILL_CORRECT = {
  price: "wp.catalog.priceStillCorrect",
  stock: "wp.catalog.stockStillCorrect",
  details: "wp.catalog.detailsStillCorrect",
} as const;

const CONFIRMS = {
  price: "wp.offer.edit.confirms.price",
  stock: "wp.offer.edit.confirms.stock",
  details: "wp.offer.edit.confirms.details",
} as const;

export type StampContext = {
  locale: Locale;
  edit: OfferEdit;
  model: Model;
  /** Whose words the page speaks (DEC-112). */
  words: BusinessKind;
  actions: CardActions;
  now: number;
};

type StampProps = StampContext & {
  part: ConfirmPart;
  stamp: OfferStamp;
  isChanged: boolean;
  canConfirm: boolean;
};

export function StampLine(props: StampProps) {
  const { locale, edit, part } = props;
  const id = stampIdOf(part);
  return (
    <>
      <p>
        <Freshness
          id={id}
          stamp={props.stamp}
          validUntil={props.model.base.offer.validUntil}
          now={props.now}
          isStock={part === "stock"}
        />
      </p>
      {props.isChanged && <p className="offer-hint">{tpAs(locale, props.words, CONFIRMS[part])}</p>}
      {!props.isChanged && props.canConfirm && (
        <p>
          <button
            type="button"
            aria-disabled={edit.isConfirmLocked}
            aria-describedby={`${id} ${CONFIRMS_ONLY_ID}`}
            onClick={() => void edit.confirm(part)}
          >
            {tp(locale, STILL_CORRECT[part])}
          </button>
        </p>
      )}
    </>
  );
}

/** Which "Still correct" the person may press: the list's rules (S-105, E3-UX3 c and i). */
export function canConfirmOf(part: ConfirmPart, context: StampContext): boolean {
  const { actions, model } = context;
  if (part === "price") return actions.confirmPrice;
  if (part === "details") return actions.confirmDetails;
  const stock = model.base.offer.stock;
  return (
    actions.saveStock &&
    stock !== null &&
    stock.freshness !== "FRESH" &&
    model.base.held.stockStatus !== ""
  );
}

/** E3-UX3 f: after a confirm, focus goes to its stamp line, which now says "just now". */
export function useStampFocus(shown: OfferEdit["stampShown"]) {
  useEffect(() => {
    if (shown.part !== null) document.getElementById(stampIdOf(shown.part))?.focus();
  }, [shown]);
}

/** E3-UX4 b to d: the flag as text, the value saved now, and "Use the saved version". */
export function FlagLine(props: StampContext & { group: EditGroup }) {
  const { locale, edit, model, group } = props;
  if (model.flags.get(group) !== "kept") return null;
  return (
    <div className="offer-flag">
      <p id={flagIdOf(group)}>{tp(locale, "wp.offer.edit.flag")}</p>
      {savedNowOf(group, model.base.offer, locale)}
      <button
        type="button"
        aria-disabled={edit.isLocked}
        onClick={() => {
          if (!edit.isLocked) edit.takeSaved(group, groupNameOf(group, locale, props.words));
        }}
      >
        {tp(locale, "wp.offer.edit.flag.useSaved")}
      </button>
    </div>
  );
}
