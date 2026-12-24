// @vitest-environment node
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { PAGES } from "./pages";

// ST-088 design §3: the API refuses a report with a word it doesn't know, and a refused report is a
// fault nobody hears of. So every list here is the API's own (ClientErrorRules).

const root = join(process.cwd(), "..");
const rules = readFileSync(
  join(root, "backend/src/Modules/Analytics/ItsNearby.Modules.Analytics", "ClientErrors.cs"),
  "utf8",
);
const web = (file: string) => readFileSync(join(process.cwd(), "src/lib/faults", file), "utf8");

const wordsIn = (text: string) => [...text.matchAll(/"([^"]+)"/g)].map(([, word]) => word);
/** The API's list, without its own word for anything else. */
function known(list: string): (string | undefined)[] {
  const body = new RegExp(`> ${list} = Set\(([^;]+)\);`).exec(rules)?.[1] ?? "";
  return wordsIn(body).sort();
}
const between = (text: string, start: string, end: string) =>
  text.slice(text.indexOf(start), text.indexOf(end, text.indexOf(start)));

describe("the web and the API hold the same lists", () => {
  it("pages", () => expect([...PAGES].sort()).toEqual(known("Pages")));

  it("types of error", () =>
    expect(wordsIn(between(web("describe.ts"), "const NAMES", "]);")).sort()).toEqual(
      known("Names"),
    ));

  it("answers that couldn't be read", () =>
    expect(wordsIn(between(web("unreadable.ts"), "export type AnswerCode", ";")).sort()).toEqual(
      known("Codes"),
    ));

  it("kinds of failure", () => {
    const said = [...web("describe.ts").matchAll(/problem: "([^"]+)"/g)].map(([, word]) => word);
    expect([...new Set(said)].sort()).toEqual(known("Problems"));
  });

  it("the shape of a script's name", () => {
    const api = /"\^(chunks.+)\\z"/.exec(rules)?.[1];
    const ours = /\/\^(chunks.+)\$\/;/.exec(web("describe.ts"))?.[1];
    // The two languages escape these differently.
    const plain = (shape = "") => shape.replaceAll("\\/", "/").replaceAll("\\[", "[");
    expect(api).toContain("[0-9a-f]{16}");
    expect(plain(ours)).toBe(plain(api));
  });
});
