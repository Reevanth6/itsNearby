import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { englishProvider, isProviderCopyKey, kannadaProvider, tp } from "./copy-provider";

// ST-053 slice b (design §17.3): every provider string exists in English and Kannada (NFR-11.4),
// and the provider pages hold no English literal of their own (copy through tp() and t()).

const placeholders = (text: string) =>
  [...text.matchAll(/\{(\w+)[,}]/g)].map((match) => match[1]).sort();

describe("the provider copy", () => {
  it("has every key in both languages, with the same placeholders", () => {
    expect(Object.keys(kannadaProvider).sort()).toEqual(Object.keys(englishProvider).sort());
    for (const [key, english] of Object.entries(englishProvider)) {
      const kannada = kannadaProvider[key as keyof typeof englishProvider];
      expect(kannada.trim(), key).not.toBe("");
      expect(new Set(placeholders(kannada)), key).toEqual(new Set(placeholders(english)));
    }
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
    const pages = readdirSync(folder).filter(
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
