// Class batches' codes (ST-053 slice e2; 08 G-3, `BatchRules`): a batch's days are ISO weekday
// codes, and its age group and level the class attributes' codes (0015, DEC-012 §6), worded as
// 0065 labels them (E2-UX11). Information only: there is no seat or booking field (INV-01).

export const BATCH_DAYS = ["MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN"] as const;
export const AGE_GROUPS = ["UNDER_5", "AGE_5_TO_12", "AGE_13_TO_17", "ADULTS", "ALL_AGES"] as const;
export const LEVELS = ["BEGINNER", "INTERMEDIATE", "ADVANCED", "ALL_LEVELS"] as const;

/** `Catalog:MaxBatchesPerOffer`'s default; the API's `too_many` is still mapped. */
export const MAX_BATCHES = 10;
/** `BatchRules.MaxNoteLength`. */
export const MAX_NOTE_LENGTH = 100;

/** The ISO day number (1 = Monday) of a day code, for its name (`hours-text.ts dayName`). */
export function isoDayOf(code: string): number {
  return BATCH_DAYS.indexOf(code as (typeof BATCH_DAYS)[number]) + 1;
}
