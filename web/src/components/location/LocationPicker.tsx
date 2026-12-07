"use client";

import { useRef } from "react";
import { CurrentLocation } from "@/components/location/CurrentLocation";
import { LocalitySearch } from "@/components/location/LocalitySearch";
import { SavedPlaces } from "@/components/location/SavedPlaces";
import { t, type Locale } from "@/lib/i18n";
import type { Choice, SavedPlace } from "@/lib/location";

type PickerProps = {
  id: string;
  locale: Locale;
  /** The chosen origin the visitor may save as a place, if any (LOC-02). */
  savable: Choice | null;
  savedPlaces: readonly SavedPlace[];
  onChoose: (choice: Choice) => void;
  onClose: () => void;
};

/**
 * SCR-MC-02 on the web: current location, locality search and saved places. No map (ADR-13), and no
 * Bengaluru centre (owner, DEC-016). Escape closes it.
 */
export function LocationPicker({
  id,
  locale,
  savable,
  savedPlaces,
  onChoose,
  onClose,
}: PickerProps) {
  const search = useRef<HTMLInputElement>(null);
  const titleId = `${id}-title`;

  return (
    <section
      id={id}
      className="location-picker"
      aria-labelledby={titleId}
      onKeyDown={(event) => {
        if (event.key === "Escape") onClose();
      }}
    >
      <h2 id={titleId}>{t(locale, "location.picker")}</h2>
      {/* LOC-01.2 screen: without a fix, the locality search takes over. */}
      <CurrentLocation
        locale={locale}
        onChoose={onChoose}
        onUnavailable={() => search.current?.focus()}
      />
      <LocalitySearch ref={search} locale={locale} onChoose={onChoose} />
      <SavedPlaces locale={locale} places={savedPlaces} savable={savable} onChoose={onChoose} />
      <p className="picker-actions">
        <button type="button" onClick={onClose}>
          {t(locale, "location.close")}
        </button>
      </p>
    </section>
  );
}
