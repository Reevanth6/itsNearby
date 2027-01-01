/**
 * The kinds of business that can't join yet (ST-064, DEC-078), by the check that each waits for,
 * with the categories it covers. The API decides what is closed; this only says why (BUG-081). A
 * kind that opens leaves this list: `closed-kinds.test.ts` compares it with the migrations.
 */
export const CLOSED_KINDS = [
  {
    code: "MEDICAL",
    slugs: [
      "clinics-doctors",
      "general-physician",
      "dentist",
      "paediatrician",
      "gynaecologist",
      "dermatologist",
      "ent-specialist",
      "hospitals-nursing-homes",
      "ayush",
    ],
  },
  { code: "HOME_FOOD", slugs: ["home-made-food-tiffin"] },
  { code: "TUTORS", slugs: ["home-tutors"] },
  {
    code: "HOME_HELP",
    slugs: [
      "babysitters-nannies",
      "elder-care-attendants",
      "maids-housekeeping",
      "cooks",
      "personal-drivers",
    ],
  },
  { code: "SPA", slugs: ["spa-massage"] },
  { code: "REAL_ESTATE", slugs: ["real-estate-agents"] },
  { code: "MONEY", slugs: ["money-exchange", "gold-loan", "banks-atms"] },
  { code: "LAWYERS", slugs: ["lawyers-advocates", "notary"] },
  { code: "DOCUMENTS", slugs: ["rto-documentation-agents", "documentation-agents"] },
] as const;

export type ClosedKind = (typeof CLOSED_KINDS)[number]["code"];

/** Why this category is closed; null for one closed since this was written. */
export const closedKindOf = (slug: string): ClosedKind | null =>
  CLOSED_KINDS.find(({ slugs }) => slugs.some((known) => known === slug))?.code ?? null;

/** Where the "For businesses" page says who can join. */
export const WHO_CAN_JOIN = "who-can-join";
