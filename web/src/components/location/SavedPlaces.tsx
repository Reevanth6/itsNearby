"use client";

import { useId, useState, type FormEvent } from "react";
import { FormField } from "@/components/FormField";
import { choiceName, placeName } from "@/components/location/origin-text";
import { useFieldProblems } from "@/components/use-field-problems";
import type { FieldProblems } from "@/lib/field-problems";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import {
  MAX_PLACE_NAME_LENGTH,
  MAX_SAVED_PLACES,
  removePlace,
  savePlace,
  type Choice,
  type PlaceName,
  type SavedLocationLabel,
  type SavedPlace,
} from "@/lib/location";
import { randomId } from "@/lib/random-id";

const LABELS: readonly { label: SavedLocationLabel; key: CopyKey }[] = [
  { label: "HOME", key: "location.home" },
  { label: "WORK", key: "location.work" },
  { label: "OTHER", key: "location.other" },
];

type SavedPlacesProps = {
  locale: Locale;
  places: readonly SavedPlace[];
  savable: Choice | null;
  onChoose: (choice: Choice) => void;
};

/**
 * LOC-02 for guests: places kept on this device, chosen without changing the others (AC-LOC-02).
 * Synced places and the offer to merge these at sign-in are ST-072 (ARC-07.2).
 */
export function SavedPlaces({ locale, places, savable, onChoose }: SavedPlacesProps) {
  const headingId = useId();
  if (places.length === 0 && savable === null) return null;

  return (
    <section className="saved-places" aria-labelledby={headingId}>
      <h3 id={headingId}>{t(locale, "location.saved")}</h3>
      {places.length > 0 && (
        <ul className="choices">
          {places.map((place) => {
            const name = placeName(locale, place);
            return (
              <li key={place.id}>
                <button type="button" onClick={() => onChoose(placeChoice(place))}>
                  {name}
                  {place.localityName !== null && (
                    <>
                      {" · "}
                      <span className="muted">{place.localityName}</span>
                    </>
                  )}
                </button>{" "}
                <button type="button" className="link" onClick={() => removePlace(place.id)}>
                  {format(t(locale, "location.remove"), { name })}
                </button>
              </li>
            );
          })}
        </ul>
      )}
      {savable !== null && <SavePlaceForm locale={locale} savable={savable} />}
    </section>
  );
}

type SavePlaceFormProps = { locale: Locale; savable: Choice };

type Typed = { label: SavedLocationLabel; name: string };

/** What the last save said, but for the name's own problem, which is said at the name. */
type Message = { text: string; isProblem: boolean };

function SavePlaceForm({ locale, savable }: SavePlaceFormProps) {
  const [label, setLabel] = useState<SavedLocationLabel>("HOME");
  const [name, setName] = useState("");
  const [message, setMessage] = useState<Message | null>(null);
  const nameId = useId();
  const problemsOf = (typed: Typed): FieldProblems =>
    typed.label === "OTHER" && typed.name.trim() === ""
      ? { name: t(locale, "location.nameRequired") }
      : {};
  const { form, problems, check, refuseUnseen } = useFieldProblems({ label, name }, problemsOf);

  function save(event: FormEvent) {
    event.preventDefault();
    setMessage(null);
    if (!check()) return;
    const naming: PlaceName =
      label === "OTHER" ? { label, customName: name.trim() } : { label, customName: null };
    // Checked against what storage holds now, not this page's list (another tab may have saved).
    const problem = savePlace({
      ...naming,
      id: randomId(),
      point: savable.point,
      localityId: savable.localityId,
      localityName: savable.source === "LOCALITY" ? savable.label : null,
    });
    if (problem === "tooMany") {
      const text = format(t(locale, "location.tooMany"), { max: MAX_SAVED_PLACES });
      return setMessage({ text, isProblem: true });
    }
    // A name is there: `check` asked for it.
    if (problem !== null) {
      const text = format(t(locale, "location.nameTaken"), { name: name.trim() });
      return refuseUnseen({ name: text });
    }
    const text = format(t(locale, "location.savedPlace"), { name: placeName(locale, naming) });
    setMessage({ text, isProblem: false });
    setName("");
  }

  return (
    <form ref={form} className="save-place" onSubmit={save} noValidate>
      <fieldset>
        <legend>
          {format(t(locale, "location.saveAs"), { label: choiceName(locale, savable) })}
        </legend>
        {LABELS.map((option) => (
          <label key={option.label} className="check">
            <input
              type="radio"
              name="place-label"
              value={option.label}
              checked={label === option.label}
              onChange={() => setLabel(option.label)}
            />
            {t(locale, option.key)}
          </label>
        ))}
        {label === "OTHER" && (
          <FormField id={nameId} label={t(locale, "location.placeName")} problem={problems.name}>
            {(control) => (
              <input
                {...control}
                value={name}
                maxLength={MAX_PLACE_NAME_LENGTH}
                onChange={(event) => setName(event.target.value)}
              />
            )}
          </FormField>
        )}
      </fieldset>
      <button type="submit">{t(locale, "location.save")}</button>
      <p role="status" className={message?.isProblem ? "error" : "muted"}>
        {message?.text}
      </p>
    </form>
  );
}

function placeChoice(place: SavedPlace): Choice {
  const naming: PlaceName =
    place.label === "OTHER"
      ? { label: "OTHER", customName: place.customName }
      : { label: place.label, customName: null };
  return {
    source: "SAVED",
    point: place.point,
    localityId: place.localityId,
    place: naming,
    chosenAt: new Date().toISOString(),
  };
}
