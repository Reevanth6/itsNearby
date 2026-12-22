import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { tp } from "@/lib/copy-provider";
import {
  AGE_GROUPS,
  BATCH_DAYS,
  isoDayOf,
  LEVELS,
  MAX_BATCHES,
  MAX_NOTE_LENGTH,
} from "./offer-batches";

// ST-053 slice e2 (08 G-3, E2-UX11): a batch's codes are the class attributes' (0015), worded as
// 0065 labels them, and its limits are the API's. Read from the sources, so a change there
// fails here.

const root = join(process.cwd(), "..");
const labels = readFileSync(
  join(root, "infra", "db", "migrations", "0065_taxonomy_enum_labels.sql"),
  "utf8",
);
const batchRules = readFileSync(
  join(root, "backend", "src", "Modules", "Catalog", "ItsNearby.Modules.Catalog", "BatchRules.cs"),
  "utf8",
);
const settings = JSON.parse(
  readFileSync(join(root, "backend", "src", "Host.Api", "appsettings.json"), "utf8"),
) as { Catalog: { MaxBatchesPerOffer: number } };

/** A Postgres text[] literal's items: `{a,"b c"}` → ["a", "b c"]. */
const itemsOf = (literal: string) =>
  [...literal.matchAll(/"([^"]*)"|([^,{}]+)/g)].map((match) => match[1] ?? match[2]);

/** 0065's codes, English and Kannada labels for one attribute key. */
function labelled(key: string) {
  const row = new RegExp(`\\('${key}', '(\\{[^']*\\})',\\s*'(\\{[^']*\\})',\\s*'(\\{[^']*\\})'`);
  const found = row.exec(labels);
  if (found === null) throw new Error(`0065 has no row for ${key}`);
  const [, codes, en, kn] = found as unknown as [string, string, string, string];
  return { codes: itemsOf(codes), en: itemsOf(en), kn: itemsOf(kn) };
}

describe("a batch's codes and words", () => {
  it("takes the age groups' codes, in 0065's English and Kannada words", () => {
    const row = labelled("age_group");
    expect(AGE_GROUPS).toEqual(row.codes);
    expect(AGE_GROUPS.map((code) => tp("en", `wp.offer.age.${code}`))).toEqual(row.en);
    expect(AGE_GROUPS.map((code) => tp("kn", `wp.offer.age.${code}`))).toEqual(row.kn);
  });

  it("takes the levels' codes, in 0065's English and Kannada words", () => {
    const row = labelled("level");
    expect(LEVELS).toEqual(row.codes);
    expect(LEVELS.map((code) => tp("en", `wp.offer.level.${code}`))).toEqual(row.en);
    expect(LEVELS.map((code) => tp("kn", `wp.offer.level.${code}`))).toEqual(row.kn);
  });

  it("keeps the API's limits", () => {
    expect(MAX_BATCHES).toBe(settings.Catalog.MaxBatchesPerOffer);
    expect(batchRules).toContain(`public const int MaxNoteLength = ${MAX_NOTE_LENGTH};`);
  });

  it("numbers the days as ISO does, Monday first", () => {
    expect(BATCH_DAYS.map(isoDayOf)).toEqual([1, 2, 3, 4, 5, 6, 7]);
  });
});
