"use client";

import { useId, useState, type FormEvent } from "react";
import { choiceName, placeName } from "@/components/location/origin-text";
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
  type SavePlaceProblem,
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

/** What the last save said: [problem] is null when it saved. */
type Message = { text: string; problem: SavePlaceProblem | null };

function SavePlaceForm({ locale, savable }: SavePlaceFormProps) {
  const [label, setLabel] = useState<SavedLocationLabel>("HOME");
  const [name, setName] = useState("");
  const [message, setMessage] = useState<Message | null>(null);
  const nameId = useId();
  const messageId = useId();

  function save(event: FormEvent) {
    event.preventDefault();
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
    if (problem !== null) {
      setMessage({ text: problemText(locale, problem, name), problem });
      return;
    }
    setMessage({
      text: format(t(locale, "location.savedPlace"), { name: placeName(locale, naming) }),
      problem: null,
    });
    setName("");
  }

  return (
    <form className="save-place" onSubmit={save} noValidate>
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
          <>
            <label htmlFor={nameId}>{t(locale, "location.placeName")}</label>
            <input
              id={nameId}
              value={name}
              maxLength={MAX_PLACE_NAME_LENGTH}
              aria-invalid={message?.problem === "nameRequired" || message?.problem === "nameTaken"}
              aria-describedby={messageId}
              onChange={(event) => setName(event.target.value)}
            />
          </>
        )}
      </fieldset>
      <button type="submit">{t(locale, "location.save")}</button>
      <p id={messageId} role="status" className={message?.problem ? "error" : "muted"}>
        {message?.text}
      </p>
    </form>
  );
}

function problemText(locale: Locale, problem: SavePlaceProblem, name: string): string {
  switch (problem) {
    case "nameRequired":
      return t(locale, "location.nameRequired");
    case "nameTaken":
      return format(t(locale, "location.nameTaken"), { name: name.trim() });
    case "tooMany":
      return format(t(locale, "location.tooMany"), { max: MAX_SAVED_PLACES });
  }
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
