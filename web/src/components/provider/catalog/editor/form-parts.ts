import type { ReactNode } from "react";
import { tpAs, type BusinessKind } from "@/lib/business-kind";
import type { ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { OfferCategory } from "@/lib/offer-category";
import type { FieldFrame } from "./fields";
import type { OfferDraft, OfferKind } from "./offer-draft";
import type { EditGroup } from "./offer-edit";
import { fieldIdOf } from "./offer-errors";

// What each group of the offer form is given (ST-053 slice e2; design §41.10 "The form"): the
// draft, its category and kind, each field's problem in words (by the API's field name), whether a
// save holds the form, and one way to change the draft.

export type PartProps = {
  locale: Locale;
  draft: OfferDraft;
  category: OfferCategory;
  kind: OfferKind | null;
  /** Whose words the form speaks: its category's (DEC-112). */
  words: BusinessKind;
  /** Each problem's words, by the API's field name. */
  problems: ReadonlyMap<string, string>;
  isLocked: boolean;
  /** 40.6b's `locationType` is SERVICE_AREA_ONLY: descriptions warn of a home address (S-79). */
  isServiceArea: boolean;
  update: (change: Partial<OfferDraft>) => void;
  /** On edit only (ST-053 e3a): each group's stamp and flag, and the flag a field names. */
  edit?: EditParts;
};

export type EditParts = {
  headerOf: (group: EditGroup) => ReactNode;
  /** What else describes a field: its group's flag, and identity's hint (E3b-UX-m3). */
  describedByOf: (field: string) => string | undefined;
  /** Whether the brand and model are drawn (`drawsBrand`). */
  hasBrand: boolean;
  /** E3-UX7 d: "Ended on {date}." for an ended offer, drawn in its date field. */
  endedOn: string | null;
};

type FrameExtra = {
  /** One sentence, or several said in order. */
  hint?: ProviderCopyKey | readonly ProviderCopyKey[];
  isRequired?: boolean;
  id?: string;
};

/** The frame of a field the API names `field`, labelled by `label`. */
export function frameOf(
  props: PartProps,
  field: string,
  label: ProviderCopyKey,
  extra: FrameExtra = {},
): FieldFrame {
  const { locale, words } = props;
  const hints = extra.hint === undefined ? [] : [extra.hint].flat();
  return {
    id: extra.id ?? fieldIdOf(field),
    locale,
    label: tpAs(locale, words, label),
    hint: hints.length === 0 ? undefined : hints.map((key) => tpAs(locale, words, key)).join(" "),
    isRequired: extra.isRequired,
    problem: props.problems.get(field) ?? null,
    isLocked: props.isLocked,
    alsoDescribedBy: props.edit?.describedByOf(field),
  };
}
