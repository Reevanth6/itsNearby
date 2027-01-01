import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { CLOSED_KINDS, closedKindOf } from "./closed-kinds";

// BUG-081: the page and the form say who can't join; the migrations decide it (ST-064, DEC-078).

const MIGRATIONS = join(import.meta.dirname, "../../../infra/db/migrations");
const sqlOf = (file: string) => readFileSync(join(MIGRATIONS, file), "utf8");
const files = readdirSync(MIGRATIONS).filter((file) => file.endsWith(".sql"));
const COLUMN = "is_closed_to_businesses";

/** The kinds of doctor have no row of their own: they are closed with "Clinics & doctors". */
const DOCTORS = [
  "general-physician",
  "dentist",
  "paediatrician",
  "gynaecologist",
  "dermatologist",
  "ent-specialist",
];

/** Every kind that `wp.closed.*.instead` says can join. */
const NAMED_AS_OPEN = [
  ["pharmacy", "eye-clinics-opticians", "veterinary-clinics"],
  ["restaurants", "bakery", "catering"],
  ["day-care-creche", "manpower-agencies"],
  ["academic-tuition"],
  ["salon-barber", "beauty-parlour", "gym"],
  ["pg-hostels", "service-apartments-guest-houses"],
  ["ca-tax-gst-filing", "insurance-agents"],
  ["insurance-agents", "translation"],
  ["driving-school"],
].flat();

describe("the kinds of business that can't join yet", () => {
  it("are the ones that the database closes, and no migration has changed them since", () => {
    // A later file that opens or closes a kind: change CLOSED_KINDS and its words, then this list.
    const closing = files.filter((file) => sqlOf(file).includes(COLUMN));
    expect(closing).toEqual([
      "0069_category_closed_to_businesses.sql",
      "0091_lawyers_closed_to_businesses.sql",
    ]);
    const closed = closing.flatMap((file) => {
      const [, list] = sqlOf(file).split("category.slug IN (");
      expect(list, `${file} lists the closed kinds after \`category.slug IN (\``).toBeDefined();
      return [...list.matchAll(/'([a-z-]+)'/g)].map(([, slug]) => slug);
    });
    expect(closed).toHaveLength(19);

    const said = CLOSED_KINDS.flatMap(({ slugs }) => [...slugs]);
    expect([...said].sort()).toEqual([...closed, ...DOCTORS].sort());
  });

  it("never include one that we say can join, and each of those exists", () => {
    const seeded = files.map(sqlOf).join("\n");
    for (const slug of NAMED_AS_OPEN) {
      expect(seeded, slug).toContain(`'${slug}'`);
      expect(closedKindOf(slug), slug).toBeNull();
    }
  });

  it("have a reason by category, and none for one that this doesn't know", () => {
    expect(closedKindOf("dentist")).toBe("MEDICAL");
    expect(closedKindOf("gold-loan")).toBe("MONEY");
    expect(closedKindOf("notary")).toBe("LAWYERS"); // BUG-103
    expect(closedKindOf("closed-tomorrow")).toBeNull();
  });
});
