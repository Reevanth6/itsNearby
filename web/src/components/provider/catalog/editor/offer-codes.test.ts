import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { tp } from "@/lib/copy-provider";
import { aCategory } from "./editor-fixtures";
import { refusalOf, wordsOf } from "./offer-errors";

// ST-053 slice e2 (design §41.10 "Codes", E2-UX5, S-80): every code the API's sources can send the
// editor has its own words, read from the C# itself so a code added there fails here first.

const backend = join(process.cwd(), "..", "backend", "src");
const catalogErrors = readFileSync(
  join(backend, "Modules", "Catalog", "ItsNearby.Modules.Catalog", "CatalogErrors.cs"),
  "utf8",
);
const sharedErrors = readFileSync(
  join(backend, "BuildingBlocks", "ItsNearby.SharedKernel", "Errors.cs"),
  "utf8",
);

/** The string constants of one C# class, in the order written. */
function constantsOf(source: string, className: string): Map<string, string> {
  const start = source.indexOf(`public static class ${className}`);
  const body = source.slice(start, source.indexOf("\n}", start));
  const constants = [...body.matchAll(/public const string (\w+) = "([a-z_]+)";/g)];
  return new Map(constants.map(([, name, value]) => [name as string, value as string]));
}

const fieldCodes = constantsOf(catalogErrors, "FieldCodes");
const refusalCodes = constantsOf(catalogErrors, "CatalogErrors");
const sharedCodes = constantsOf(sharedErrors, "ErrorCodes");
/** `FieldCodes`' "// Copy (design §23.12)." block: API-50.11's, never the editor's. */
const COPY_ONLY = [
  "same_branch",
  "duplicate",
  "source_suspended",
  "source_removed",
  "item_not_available",
  "already_offered",
];
/** API-50.6's, for the list's availability buttons (ST-111): never the editor's. */
const CONFIRM_ONLY = ["not_a_rental"];
const ELSEWHERE = [...COPY_ONLY, ...CONFIRM_ONLY];
const fallback = tp("en", "wp.offer.err.fallback");
const english = {
  category: aCategory(),
  words: "general" as const,
  locale: "en" as const,
  lastDayText: "20 Dec 2027",
};

describe("the API's codes", () => {
  it("are read from the C# sources", () => {
    expect(fieldCodes.size).toBeGreaterThan(30);
    expect(refusalCodes.get("PriceTypeNotAllowed")).toBe("price_type_not_allowed");
    expect(sharedCodes.get("Conflict")).toBe("conflict");
  });

  it.each([...fieldCodes.values()].filter((code) => !ELSEWHERE.includes(code)))(
    "word the field code %s",
    (code) => {
      expect(wordsOf({ field: "newItem.name", code }, english)).not.toBe(fallback);
    },
  );

  it("leave the codes of the copy and the confirmation to the fallback, on purpose", () => {
    for (const code of ELSEWHERE) {
      expect([...fieldCodes.values()]).toContain(code);
      expect(wordsOf({ field: "newItem.name", code }, english)).toBe(fallback);
    }
  });

  it.each([...refusalCodes.values()])("word the refusal %s", (code) => {
    expect(refusalOf(code).key).not.toBe("wp.offer.err.fallback");
  });

  it("word a conflict on the SKU and on the item, and a reused key", () => {
    const conflict = sharedCodes.get("Conflict") as string;
    expect(wordsOf({ field: "sku", code: conflict }, english)).not.toBe(fallback);
    expect(wordsOf({ field: "catalogItemId", code: conflict }, english)).not.toBe(fallback);
    const reused = sharedCodes.get("IdempotencyKeyReused") as string;
    expect(refusalOf(reused).key).toBe("wp.offer.refused.keyReused");
  });
});
