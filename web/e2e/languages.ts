import { test } from "@playwright/test";

// The languages the build under test offers (ST-096, DEC-071): English only at launch. Build and
// run with `NEXT_PUBLIC_LANGUAGES=en,kn` for both; the Kannada tests then run again.

export const isKannadaOffered = process.env.NEXT_PUBLIC_LANGUAGES === "en,kn";

export const LOCALES: readonly ("en" | "kn")[] = isKannadaOffered ? ["en", "kn"] : ["en"];

/** For a layout test: Kannada while it is offered, as its words are the wider and taller ones. */
export const WIDEST_LOCALE = isKannadaOffered ? "kn" : "en";

/** At the top of a test of the Kannada pages: skipped while they aren't offered. */
export function needsKannada(): void {
  test.skip(!isKannadaOffered, "Kannada isn't offered at launch (ST-096)");
}
