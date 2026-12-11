"use client";

import { useEffect, useId, useRef, useState } from "react";
import { LocationPicker } from "@/components/location/LocationPicker";
import { originText } from "@/components/location/origin-text";
import { useOrigin, type VisitorOrigin } from "@/components/location/use-origin";
import { t, type Locale } from "@/lib/i18n";
import {
  chooseOrigin,
  savableChoice,
  urlPoint,
  type Choice,
  type Origin,
  type StoredLocation,
} from "@/lib/location";

// The DB-IP Lite licence (CC BY 4.0) asks for this link wherever the approximate area shows.
const DB_IP_URL = "https://db-ip.com";

type ChipProps = {
  locale: Locale;
  /** The search form the origin goes with, as hidden `lat` and `lon` fields (SCR-WC-02 URL). */
  formId: string;
};

/**
 * The search origin next to the search box (UX `LocationChip`, LOC-01.9): it names where searches
 * start from and opens the picker (SCR-MC-02). Nothing is asked of the browser until the visitor
 * taps "Use current location" (LOC-01.1).
 */
export function LocationChip({ locale, formId }: ChipProps) {
  const visitor = useOrigin(locale);
  return (
    <OriginChip locale={locale} visitor={visitor}>
      {visitor.origin !== null && <OriginFields formId={formId} origin={visitor.origin} />}
    </OriginChip>
  );
}

type OriginChipProps = {
  locale: Locale;
  visitor: VisitorOrigin;
  /** Told of a newly chosen origin, after it is kept: the results page searches from it. */
  onChosen?: (choice: Choice) => void;
  /** The page can't go on without an area (DEC-016): the picker opens by itself. */
  isAreaNeeded?: boolean;
  children?: React.ReactNode;
};

/** The chip for a page that owns the visitor's origin itself (the results page). */
export function OriginChip({ locale, visitor, children, ...rest }: OriginChipProps) {
  // The server render and the first client render can't read this device's storage, so they show
  // SCR-WC-01's "Bengaluru" until it is read.
  return (
    <div className="location">
      {visitor.stored === null ? (
        <ChipButton locale={locale} text={t(locale, "location.bengaluru")} />
      ) : (
        <KnownOriginChip
          locale={locale}
          stored={visitor.stored}
          origin={visitor.origin}
          {...rest}
        />
      )}
      {children}
    </div>
  );
}

type KnownOriginChipProps = Omit<OriginChipProps, "visitor" | "children"> & {
  stored: StoredLocation;
  origin: Origin | null;
};

function KnownOriginChip({
  locale,
  stored,
  origin,
  onChosen,
  isAreaNeeded = false,
}: KnownOriginChipProps) {
  const [isPickerOpen, setPickerOpen] = useState(false);
  const chip = useRef<HTMLButtonElement>(null);
  const pickerId = useId();

  useEffect(() => {
    if (isAreaNeeded) setPickerOpen(true);
  }, [isAreaNeeded]);

  function closePicker() {
    setPickerOpen(false);
    chip.current?.focus();
  }

  function choose(choice: Choice) {
    chooseOrigin(choice);
    closePicker();
    onChosen?.(choice);
  }

  return (
    <>
      <ChipButton
        ref={chip}
        locale={locale}
        text={origin === null ? t(locale, "location.bengaluru") : originText(locale, origin)}
        pickerId={pickerId}
        isPickerOpen={isPickerOpen}
        onClick={() => (isPickerOpen ? closePicker() : setPickerOpen(true))}
      />
      {origin !== null && (
        <OriginNotice locale={locale} origin={origin} onSetArea={() => setPickerOpen(true)} />
      )}
      {isPickerOpen && (
        <LocationPicker
          id={pickerId}
          locale={locale}
          savable={savableChoice(origin)}
          savedPlaces={stored.savedPlaces}
          onChoose={choose}
          onClose={closePicker}
        />
      )}
    </>
  );
}

type ChipButtonProps = {
  ref?: React.Ref<HTMLButtonElement>;
  locale: Locale;
  text: string;
  pickerId?: string;
  isPickerOpen?: boolean;
  onClick?: () => void;
};

function ChipButton({
  ref,
  locale,
  text,
  pickerId,
  isPickerOpen = false,
  onClick,
}: ChipButtonProps) {
  return (
    <button
      ref={ref}
      type="button"
      className="chip"
      // The name starts with the visible text (WCAG 2.5.3); the hint says what the place is for.
      aria-label={`${text}, ${t(locale, "location.chipHint")}`}
      aria-expanded={isPickerOpen}
      aria-controls={isPickerOpen ? pickerId : undefined}
      onClick={onClick}
    >
      {text}
    </button>
  );
}

/**
 * An area chosen by name goes with the search as `lat` and `lon` (LOC-01.9). A saved place, a
 * fix, the approximate area and nothing chosen send none: the results page starts from the
 * visitor's origin itself, or asks for an area (LOC-01.7, DEC-016, DEC-026 items 3 and 7).
 */
function OriginFields({ formId, origin }: { formId: string; origin: Origin }) {
  const point = urlPoint(origin);
  if (point === null) return null;
  return (
    <>
      <input type="hidden" form={formId} name="lat" value={point.lat} />
      <input type="hidden" form={formId} name="lon" value={point.lon} />
    </>
  );
}

type NoticeProps = { locale: Locale; origin: Origin; onSetArea: () => void };

function OriginNotice({ locale, origin, onSetArea }: NoticeProps) {
  switch (origin.kind) {
    case "NONE":
      // The chip itself asks for an area (DEC-016).
      return null;
    case "APPROXIMATE":
      return origin.area.attribution === null ? null : (
        <p className="muted attribution">
          {/* The licence's own wording, in English on both sites. */}
          <a href={DB_IP_URL} lang="en">
            {origin.area.attribution}
          </a>
        </p>
      );
    case "CHOSEN":
      return (
        <ChosenNotice
          locale={locale}
          choice={origin.choice}
          isStale={origin.isStale}
          onSetArea={onSetArea}
        />
      );
  }
}

type ChosenNoticeProps = {
  locale: Locale;
  choice: Choice;
  isStale: boolean;
  onSetArea: () => void;
};

function ChosenNotice({ locale, choice, isStale, onSetArea }: ChosenNoticeProps) {
  const isOutside = choice.source === "CURRENT" && choice.isInServiceRegion === false;
  return (
    <>
      {/* LOC-01.6: searching outside Bengaluru is still allowed. */}
      {isOutside && <p role="status">{t(locale, "location.outside")}</p>}
      {/* LOC-01.8: a remembered fix is never refreshed on its own. */}
      {isStale && (
        <button type="button" className="link" onClick={onSetArea}>
          {t(locale, "location.stale")}
        </button>
      )}
    </>
  );
}
