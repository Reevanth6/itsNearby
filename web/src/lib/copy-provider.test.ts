import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { englishBranchHours, kannadaBranchHours } from "./copy-branch-hours";
import { englishBranchSettings, kannadaBranchSettings } from "./copy-branch-settings";
import { englishBranches, kannadaBranches } from "./copy-branches";
import { englishCatalog, kannadaCatalog } from "./copy-catalog";
import { englishClaims, kannadaClaims } from "./copy-claims";
import { englishOffer, kannadaOffer } from "./copy-offer";
import { englishOfferEdit, kannadaOfferEdit } from "./copy-offer-edit";
import { englishOfferErrors, kannadaOfferErrors } from "./copy-offer-errors";
import { englishProvider, isProviderCopyKey, kannadaProvider, tp } from "./copy-provider";

// ST-053 slice b (design §17.3): every provider string exists in English and Kannada (NFR-11.4),
// and the provider pages hold no English literal of their own (copy through tp() and t()).

const placeholders = (text: string) =>
  [...text.matchAll(/\{(\w+)[,}]/g)].map((match) => match[1]).sort();

describe("the provider copy", () => {
  it.each([
    ["slice b's", englishProvider, kannadaProvider],
    ["slice f's", englishClaims, kannadaClaims],
    ["slice c's", englishBranches, kannadaBranches],
    ["slice c2's", englishBranchSettings, kannadaBranchSettings],
    ["slice d's", englishBranchHours, kannadaBranchHours],
    ["slice e1's", englishCatalog, kannadaCatalog],
    ["slice e2's", englishOffer, kannadaOffer],
    ["slice e2's errors", englishOfferErrors, kannadaOfferErrors],
    ["slice e3's", englishOfferEdit, kannadaOfferEdit],
  ])("has every one of %s keys in both languages, with the same placeholders", (_, en, kn) => {
    const kannadaTable = kn as Record<string, string>;
    expect(Object.keys(kannadaTable).sort()).toEqual(Object.keys(en).sort());
    for (const [key, english] of Object.entries(en)) {
      const kannada = kannadaTable[key];
      expect(kannada.trim(), key).not.toBe("");
      expect(new Set(placeholders(kannada)), key).toEqual(new Set(placeholders(english)));
    }
  });

  it("shares no key between the tables, so none hides another's words", () => {
    const tables = [
      englishProvider,
      englishClaims,
      englishBranches,
      englishBranchSettings,
      englishBranchHours,
      englishCatalog,
      englishOffer,
      englishOfferErrors,
      englishOfferEdit,
    ].map(Object.keys);
    const keys = tables.flat();
    expect(new Set(keys).size).toBe(keys.length);
  });

  it("reads slice f's copy through tp() in both languages", () => {
    expect(tp("en", "wp.upload.uploading", { percent: 40 })).toBe("Uploading 40%");
    expect(tp("kn", "wp.claim.status.DRAFT")).toBe("ಇನ್ನೂ ಸಲ್ಲಿಸಿಲ್ಲ");
    expect(isProviderCopyKey("wp.claim.reason.MISMATCH")).toBe(true);
  });

  it("reads slice c's copy through tp() in both languages", () => {
    expect(tp("en", "wp.branch.lookupsLeft", { count: 4 })).toBe("4 address checks left today");
    expect(tp("kn", "wp.branches.title")).toBe("ಶಾಖೆಗಳು");
    expect(isProviderCopyKey("wp.branches.status.HIDDEN")).toBe(true);
  });

  it("reads slice d's copy through tp() in both languages", () => {
    expect(tp("en", "wp.status.hours", { count: 2, time: "6:00 pm" })).toBe(
      "2 hours (until about 6:00 pm)",
    );
    expect(tp("kn", "wp.hours.kind.OPENING")).toBe("ತೆರೆಯುವ ಸಮಯ");
    expect(isProviderCopyKey("wp.special.kind.EMERGENCY_ONLY")).toBe(true);
  });

  it("chooses the English plural by its number, and fills the rest", () => {
    expect(tp("en", "wp.error.summary", { count: 1 })).toBe(
      "Your changes weren't saved. Fix 1 field:",
    );
    expect(tp("en", "wp.error.summary", { count: 3 })).toBe(
      "Your changes weren't saved. Fix 3 fields:",
    );
    expect(
      tp("en", "wp.overview.attention.notPublishable", { branch: "Jayanagar", count: 2 }),
    ).toBe("Jayanagar: not ready to publish – 2 items missing");
    expect(tp("kn", "wp.error.summary", { count: 3 })).toBe(
      "ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿಲ್ಲ. 3 ವಿವರಗಳನ್ನು ಸರಿಪಡಿಸಿ:",
    );
  });

  it("leaves a plural as written when its number is missing", () => {
    expect(tp("en", "wp.error.summary")).toBe(englishProvider["wp.error.summary"]);
    expect(tp("en", "wp.error.summary", { count: "two" })).toBe(
      englishProvider["wp.error.summary"],
    );
  });

  it("tells the keys it holds from those it doesn't", () => {
    expect(isProviderCopyKey("wp.status.BUSY")).toBe(true);
    expect(isProviderCopyKey("wp.status.CLOSED")).toBe(false);
    expect(isProviderCopyKey("toString")).toBe(false);
  });

  it("is the only place the provider pages' words are written", () => {
    const folder = join(process.cwd(), "src", "components", "provider");
    const pages = (readdirSync(folder, { recursive: true }) as string[]).filter(
      (file) => file.endsWith(".tsx") && !file.endsWith(".test.tsx"),
    );
    expect(pages.length).toBeGreaterThan(5);
    for (const file of pages) {
      const source = readFileSync(join(folder, file), "utf8");
      // Text between JSX tags that holds a letter: words that bypass tp() and t().
      const literal = />([^<>{}=;()]*[A-Za-z][^<>{}=;()]*)<\//.exec(source);
      expect(literal?.[0], file).toBeUndefined();
    }
  });
});
