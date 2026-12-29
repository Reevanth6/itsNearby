import type { Locale } from "@/lib/i18n";

// How long to wait before trying again (UX review §26 U22): in seconds, minutes or hours,
// rounded up, so a limit of a day's changes reads "3 hours", never "10800 seconds".

const MINUTE_SECONDS = 60;
const HOUR_SECONDS = 3_600;

export function waitText(seconds: number, locale: Locale): string {
  const [value, unit] =
    seconds < MINUTE_SECONDS
      ? [Math.max(1, Math.ceil(seconds)), "second"]
      : seconds < HOUR_SECONDS
        ? [Math.ceil(seconds / MINUTE_SECONDS), "minute"]
        : [Math.ceil(seconds / HOUR_SECONDS), "hour"];
  return new Intl.NumberFormat(`${locale}-IN`, { style: "unit", unit, unitDisplay: "long" }).format(
    value,
  );
}
