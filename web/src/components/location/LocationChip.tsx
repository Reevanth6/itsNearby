"use client";

import { useEffect, useId, useRef, useState } from "react";
import { LocationPicker } from "@/components/location/LocationPicker";
import { originText } from "@/components/location/origin-text";
import { t, type Locale } from "@/lib/i18n";
import {
  activeOrigin,
  chooseOrigin,
  originPoint,
  savableChoice,
  useStoredLocation,
  type ApproximateArea,
  type Choice,
  type Origin,
  type StoredLocation,
} from "@/lib/location";
import { getApproximateArea } from "@/lib/location-api";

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
  const stored = useStoredLocation();
  // The server render and the first client render can't read this device's storage, so they show
  // SCR-WC-01's "Bengaluru" until it is read.
  return (
    <div className="location">
      {stored === null ? (
        <ChipButton locale={locale} text={t(locale, "location.bengaluru")} />
      ) : (
        <KnownLocationChip locale={locale} formId={formId} stored={stored} />
      )}
    </div>
  );
}

function KnownLocationChip({ locale, formId, stored }: ChipProps & { stored: StoredLocation }) {
  const approximate = useApproximateArea(locale, stored.lastUsed === null);
  const [isPickerOpen, setPickerOpen] = useState(false);
  const chip = useRef<HTMLButtonElement>(null);
  const pickerId = useId();
  // Until the approximate area answers, the chip doesn't know which source it will name.
  const origin =
    approximate === "loading" && stored.lastUsed === null
      ? null
      : activeOrigin(stored, approximate === "loading" ? null : approximate, Date.now());

  function closePicker() {
    setPickerOpen(false);
    chip.current?.focus();
  }

  function choose(choice: Choice) {
    chooseOrigin(choice);
    closePicker();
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
      {origin !== null && <OriginFields formId={formId} origin={origin} />}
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
 * LOC-01.7: asked once per page, only while nothing is chosen or remembered. The answer is never
 * kept; on failure the Bengaluru centre stands in (LOC-01.3).
 */
function useApproximateArea(locale: Locale, isNeeded: boolean): ApproximateArea | null | "loading" {
  const [area, setArea] = useState<ApproximateArea | null | "loading">("loading");

  useEffect(() => {
    if (!isNeeded) return;
    // Aborted when the chip goes (or StrictMode remounts it): nobody needs the answer then.
    const request = new AbortController();
    getApproximateArea(locale, request.signal)
      .catch((error: unknown) => {
        if (!request.signal.aborted) console.warn("Approximate area request failed", error);
        return null;
      })
      .then((found) => {
        if (!request.signal.aborted) setArea(found);
      });
    return () => request.abort();
  }, [locale, isNeeded]);

  return area;
}

/**
 * A chosen origin, the Bengaluru centre included, goes with the search as `lat` and `lon`
 * (LOC-01.9). The approximate area and nothing chosen send none: the search resolves them itself
 * (LOC-01.7, LOC-01.3).
 */
function OriginFields({ formId, origin }: { formId: string; origin: Origin }) {
  const point = originPoint(origin);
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
    case "DEFAULT":
      // LOC-01.3; owner, DEC-014: not shown with an approximate area.
      return (
        <p className="muted">
          {t(locale, "location.defaultBanner")}{" "}
          <button type="button" className="link" onClick={onSetArea}>
            {t(locale, "location.setArea")}
          </button>
        </p>
      );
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
