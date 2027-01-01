// BUG-099 (SRCH-04, lawyer pack 2 L-40): what the order of results depends on, as people read it.
// The list stands in the order of the API's weights (`Search:Weights`), heaviest first: the test
// beside this file fails when a weight's order changes and these words don't.

export type RankingFactor = {
  /** The weight's name in the API's settings. */
  weight: "Match" | "Geo" | "Freshness" | "Trust" | "Quality";
  title: string;
  text: string;
  /** True when it weighs the same as the one before it. */
  isEqualToPrevious: boolean;
};

export const RANKING_FACTORS: readonly RankingFactor[] = [
  {
    weight: "Match",
    title: "How well it matches",
    text: "How closely the name, brand, kind and details fit the words you typed.",
    isEqualToPrevious: false,
  },
  {
    weight: "Geo",
    title: "How near it is",
    text:
      "A shop counts for more the nearer it is to the place you search from. A business that " +
      "comes to you counts as near when it serves your area, and a little more when it serves " +
      "a smaller area.",
    isEqualToPrevious: false,
  },
  {
    weight: "Freshness",
    title: "How fresh its details are",
    text: "How recently the business confirmed its price, its stock or what its service includes.",
    isEqualToPrevious: false,
  },
  {
    weight: "Trust",
    title: "Whether we checked who runs it",
    text:
      "A verified business counts for more than one we haven't checked, and a listing that " +
      "nobody manages counts for the least. While our staff look into a possible fraud, a " +
      "verified business can count for a little less.",
    isEqualToPrevious: true,
  },
  {
    weight: "Quality",
    title: "How complete its listing is",
    text:
      "For a business: a description, its hours and its exact place. For a product or service: " +
      "a description, its details and a price. Customer ratings will count here too once there " +
      "are reviews; until then they make no difference.",
    isEqualToPrevious: false,
  },
];
