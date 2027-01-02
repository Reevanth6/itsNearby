// @vitest-environment node
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { t } from "./i18n";
import { RANKING_FACTORS } from "./ranking-factors";

// BUG-099: what we say of the order of results is what the API does. A change in backend/ runs the
// web's job too, so a changed weight is caught on its own pull request.

const backend = (path: string) =>
  readFileSync(join(process.cwd(), "..", "backend/src", path), "utf8");

/** Each weight by its name: the settings' ("Match": 0.40), or the code's own (Match = 0.40). */
function weightsIn(text: string): Map<string, number> {
  const names = RANKING_FACTORS.map(({ weight }) => weight).join("|");
  const found = text.matchAll(
    new RegExp(`"?\\b(${names})"?(?::| \\{ get; set; \\} =) (0\\.\\d+)`, "g"),
  );
  return new Map([...found].map(([, name, value]) => [name ?? "", Number(value)]));
}

const settings = backend("Host.Api/appsettings.json");
const options = backend("Modules/Search/ItsNearby.Modules.Search/SearchOptions.cs");

describe("the order of results, as we explain it", () => {
  it.each([
    ["the shipped settings", /"Weights": \{[^}]+\}/.exec(settings)?.[0] ?? ""],
    ["the code's defaults", options.slice(options.indexOf("class SearchWeights"))],
  ])("names every factor, heaviest first, by %s", (_, text) => {
    const weights = weightsIn(text);
    expect([...weights.keys()].sort()).toEqual(RANKING_FACTORS.map(({ weight }) => weight).sort());
    expect([...weights.values()].reduce((sum, weight) => sum + weight, 0)).toBeCloseTo(1);

    const inOurOrder = RANKING_FACTORS.map(({ weight }) => weights.get(weight) ?? 0);
    expect(inOurOrder).toEqual([...inOurOrder].sort((one, other) => other - one));
    expect(RANKING_FACTORS.map(({ isEqualToPrevious }) => isEqualToPrevious)).toEqual(
      inOurOrder.map((weight, index) => index > 0 && weight === inOurOrder[index - 1]),
    );
  });

  // The same five, in the same order, wherever one sentence sums them up.
  it.each(["category.paidAnswer", "business.fair.body"] as const)("%s agrees", (key) => {
    const places = ["match", " near ", "details", "we checked who runs it", "how complete"].map(
      (word) => t("en", key).indexOf(word),
    );
    expect(places).not.toContain(-1);
    expect(places).toEqual([...places].sort((one, other) => one - other));
  });
});
