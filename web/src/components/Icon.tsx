// The site's icons (ST-097 design §2 rule 5): lines drawn on a 24 px grid, in the text's colour.
// Each only repeats the words beside it, or its button's name, so none is read out.

const PATHS = {
  filters:
    "M4 7h9M17 7h3M4 17h3M11 17h9M13 7a2 2 0 1 0 4 0a2 2 0 1 0-4 0M7 17a2 2 0 1 0 4 0a2 2 0 1 0-4 0",
  close: "M6 6l12 12M18 6L6 18",
  back: "M19 12H5M11 6l-6 6l6 6",
  place:
    "M12 21s-7-6.2-7-11.5a7 7 0 0 1 14 0C19 14.8 12 21 12 21zM9.5 9.5a2.5 2.5 0 1 0 5 0a2.5 2.5 0 1 0-5 0",
  phone:
    "M5 4h4l2 5l-2.5 1.5a11 11 0 0 0 5 5L15 13l5 2v4a2 2 0 0 1-2 2A16 16 0 0 1 3 6a2 2 0 0 1 2-2",
  directions: "M12 2.5L21.5 12L12 21.5L2.5 12zM9 14v-3h6M13 8.5l2.5 2.5l-2.5 2.5",
  globe:
    "M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0M3 12h18" +
    "M12 3c3 2.6 4 5.6 4 9s-1 6.4-4 9c-3-2.6-4-5.6-4-9s1-6.4 4-9",
  check: "M5 12.5l4.5 4.5L19 7.5",
  tools:
    "M14.5 6.5a4 4 0 0 1 5-1.5L17 7.5L18.5 9L21 6.5a4 4 0 0 1-5.5 5L8 19a2 2 0 0 1-3-3l7.5-7.5a4 4 0 0 1 2-2z",
  plug: "M9 3v5M15 3v5M6 8h12v3a6 6 0 0 1-12 0zM12 17v4",
  bulb: "M9 18h6M10 21h4M8 14a6 6 0 1 1 8 0c-.7.7-1 1.5-1 2H9c0-.5-.3-1.3-1-2z",
  basket: "M3 10h18l-2 10H5zM8 10l3-6M16 10l-3-6M10 14v3M14 14v3",
  book: "M5 4h12a2 2 0 0 1 2 2v14H7a2 2 0 0 1-2-2zM5 18a2 2 0 0 1 2-2h12M9 8h6",
  shirt: "M8 4L3 7l2 4l2-1v10h10V10l2 1l2-4l-5-3a4 4 0 0 1-8 0z",
  scooter:
    "M3 17a3 3 0 1 0 6 0a3 3 0 1 0-6 0M15 17a3 3 0 1 0 6 0a3 3 0 1 0-6 0M9 17h6l1-9h-3M16 11l2 3M5 11h6l1 6",
  sparkle:
    "M11 4l1.8 5.2L18 11l-5.2 1.8L11 18l-1.8-5.2L4 11l5.2-1.8zM18.5 3v4M16.5 5h4M19 16v4M17 18h4",
  grid: "M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z",
  flag: "M6 21V4M6 4.5h11l-2.5 4l2.5 4H6",
  shop: "M4 10v10h16V10M3 10l2-6h14l2 6a3 3 0 0 1-6 0a3 3 0 0 1-6 0a3 3 0 0 1-6 0M10 20v-5h4v5",
} as const;

export type IconName = keyof typeof PATHS;

export function Icon({ name }: { name: IconName }) {
  return (
    <svg className="icon" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
      <path d={PATHS[name]} />
    </svg>
  );
}

/** The eight clusters the home page shows (DEC-011); another cluster gets the shop. */
const CLUSTER_ICONS: Partial<Record<string, IconName>> = {
  HOME_SERVICES: "tools",
  APPLIANCE_REPAIR: "plug",
  ELECTRICAL_HARDWARE: "bulb",
  EVERYDAY_RETAIL: "basket",
  CLASSES_LEARNING: "book",
  CLOTHING_TEXTILES: "shirt",
  AUTOMOTIVE: "scooter",
  BEAUTY_WELLNESS: "sparkle",
};

export function clusterIcon(code: string): IconName {
  return CLUSTER_ICONS[code] ?? "shop";
}
