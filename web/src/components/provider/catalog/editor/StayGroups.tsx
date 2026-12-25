"use client";

import { isProviderCopyKey, tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { GUESTS, INCLUSIONS, SHARING } from "@/lib/stay";
import { CheckField, Group, RadioGroup } from "./fields";
import { frameOf, type PartProps } from "./form-parts";
import type { OfferDraft } from "./offer-draft";
import { attributeInputId } from "./offer-errors";

// A room type's own groups (ST-114; design Docs/design/ST-114-pg-listings.md §4; DEC-091), in a
// category that defines them: which room it is and who can stay (PGs only), and what the rent
// includes. The rent, the terms and what to bring are a rental's (`RentalGroups`).

/** A PG says who shares a room and who can stay; a service apartment isn't asked. */
export const asksWhoStays = ({ category }: Pick<PartProps, "category">): boolean =>
  category.attributes.some(({ key }) => key === GUESTS);

export function RoomGroup(props: PartProps) {
  const { locale, draft, update } = props;
  if (!asksWhoStays(props)) return null;
  const choice = (key: string, label: "wp.stay.sharing" | "wp.stay.guests", hint?: string) => ({
    ...frameOf(props, `attributes.${key}`, label, { id: idOf(props, key), isRequired: true }),
    hint,
    options: choicesOf(props, key),
    value: draft.attributes.get(key) ?? "",
  });
  return (
    <Group legend={tp(locale, "wp.stay.room")}>
      {props.edit === undefined && <p className="offer-hint">{tp(locale, "wp.stay.once")}</p>}
      <div className="rent-periods">
        <RadioGroup
          {...choice(SHARING, "wp.stay.sharing")}
          onChange={(sharing) =>
            update({ ...namedBy(draft, sharing), attributes: withFact(draft, SHARING, sharing) })
          }
        />
        <RadioGroup
          // DEC-091 item 4: the API refuses women's rooms where the address is shown.
          {...choice(
            GUESTS,
            "wp.stay.guests",
            props.isServiceArea ? undefined : tp(locale, "wp.stay.guestsHint"),
          )}
          onChange={(guests) => update({ attributes: withFact(draft, GUESTS, guests) })}
        />
      </div>
    </Group>
  );
}

export function IncludedGroup(props: PartProps) {
  const { locale, draft, update } = props;
  return (
    <Group legend={tp(locale, "wp.stay.included")}>
      <div className="stay-included">
        {INCLUSIONS.map(([code, key]) => (
          <CheckField
            key={code}
            {...frameOf(props, `attributes.${key}`, `wp.stay.${code}`, { id: idOf(props, key) })}
            isChecked={draft.attributes.get(key) === "true"}
            // Unticked is "not said", so nothing is stored for it.
            onChange={(isOn) => update({ attributes: withFact(draft, key, isOn ? "true" : "") })}
          />
        ))}
      </div>
    </Group>
  );
}

/** An input's id is by its place in the category, as every detail's (S-90). */
const idOf = ({ category }: PartProps, key: string) =>
  attributeInputId(category.attributes.findIndex((attribute) => attribute.key === key));

const choicesOf = ({ category }: PartProps, key: string) =>
  category.attributes
    .filter((attribute) => attribute.key === key)
    .flatMap(({ choices }) =>
      choices.map(({ value, label }) => ({ value, label: label ?? value })),
    );

const withFact = (draft: OfferDraft, key: string, value: string) =>
  new Map([...draft.attributes, [key, value]]);

/** The sharing names the room until the owner types a name: an empty one, or another sharing's. */
function namedBy(draft: OfferDraft, sharing: string): Partial<OfferDraft> {
  const isOurs = (name: string, locale: Locale) =>
    name === "" ||
    ["SINGLE", "DOUBLE", "TRIPLE", "FOUR_OR_MORE"].some(
      (other) => roomName(locale, other) === name,
    );
  return {
    ...(isOurs(draft.name, "en") && { name: roomName("en", sharing) }),
    ...(isOurs(draft.nameKn, "kn") && { nameKn: roomName("kn", sharing) }),
  };
}

/** "" for a sharing this page has no name for, which the owner then types. */
function roomName(locale: Locale, sharing: string): string {
  const key = `wp.stay.name.${sharing}`;
  return isProviderCopyKey(key) ? tp(locale, key) : "";
}
