import { format, t, type Locale } from "@/lib/i18n";
import type { Choice, Origin, PlaceName } from "@/lib/location";

/** LOC-01.9: the chip always says where searches start from. */
export function originText(locale: Locale, origin: Origin): string {
  switch (origin.kind) {
    case "DEFAULT":
      return t(locale, "location.centre");
    case "APPROXIMATE":
      return format(t(locale, "location.approximateArea"), {
        locality: origin.area.locality.name,
      });
    case "CHOSEN": {
      const name = choiceName(locale, origin.choice);
      return origin.isLastUsed ? format(t(locale, "location.lastUsed"), { label: name }) : name;
    }
  }
}

export function choiceName(locale: Locale, choice: Choice): string {
  switch (choice.source) {
    case "CURRENT":
      // SCR-MC-02 (LOC-01.4): a fix less accurate than 1 km says so.
      return t(locale, choice.isApproximate ? "location.approximateFix" : "location.current");
    case "LOCALITY":
      return choice.label;
    case "SAVED":
      return placeName(locale, choice.place);
    case "CENTRE":
      return t(locale, "location.centre");
  }
}

export function placeName(locale: Locale, place: PlaceName): string {
  if (place.label === "OTHER") return place.customName;
  return t(locale, place.label === "HOME" ? "location.home" : "location.work");
}
