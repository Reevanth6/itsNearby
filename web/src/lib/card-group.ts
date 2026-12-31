export const RESULT_KINDS = ["EXACT_OFFER", "PROVIDER", "POTENTIAL_SELLER"] as const;
export type ResultKind = (typeof RESULT_KINDS)[number];

/** The headings the results come under (DEC-114): the API says which a card belongs to. */
export const RESULT_GROUPS = ["NAMED", "BUSINESS", "RELATED", "MAY_SELL"] as const;
export type ResultGroup = (typeof RESULT_GROUPS)[number];

/** Where a card belongs when the API names no heading the page has. */
const GROUP_OF_KIND: Record<ResultKind, ResultGroup> = {
  EXACT_OFFER: "NAMED",
  PROVIDER: "BUSINESS",
  POTENTIAL_SELLER: "MAY_SELL",
};

/** A shop that may sell it is never under another heading, whatever the API sends (SRCH-05.1). */
export function cardGroupOf(kind: ResultKind, group: unknown): ResultGroup {
  const named = RESULT_GROUPS.find((known) => known === group);
  return kind === "POTENTIAL_SELLER" ? "MAY_SELL" : (named ?? GROUP_OF_KIND[kind]);
}
