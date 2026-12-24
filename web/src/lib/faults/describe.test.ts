import { afterEach, describe, expect, it } from "vitest";
import { describeFault, typedTexts } from "./describe";

// ST-088 design §3 (DEC-080; security review C-3): the kind of failure and the place in our code,
// from each engine's own words, and never the message.

const HASH = "191ea19310c942e3";
const SITE = window.location.origin;

function fault(message: string, name = "TypeError", stack = "") {
  const error = new Error(message);
  error.name = name;
  error.stack = stack;
  return describeFault(error, typedTexts());
}

afterEach(() => {
  document.body.innerHTML = "";
  window.history.replaceState(null, "", "/");
});

describe("describeFault", () => {
  it.each([
    ["Cannot read properties of undefined (reading 'offers')", "read-of-undefined", "offers"],
    ["undefined is not an object (evaluating 'branch.offers')", "read-of-undefined", "offers"],
    [`can't access property "offers", branch is undefined`, "read-of-undefined", "offers"],
    ["branch is null", "read-of-undefined", "branch"],
    [
      "Cannot destructure property 'offers' of 'e' as it is undefined.",
      "read-of-undefined",
      "offers",
    ],
    ["Cannot set properties of null (setting 'value')", "set-of-undefined", "value"],
    ["branch.offers.map is not a function", "not-a-function", "map"],
    ["(intermediate value).map is not a function", "not-a-function", "map"],
    ["offers is not defined", "not-defined", "offers"],
    ["Can't find variable: offers", "not-defined", "offers"],
    ["offers is not iterable", "not-iterable", "offers"],
    ["Loading chunk 1139 failed.", "chunk-failed", undefined],
    ["Failed to fetch dynamically imported module: https://a/b", "chunk-failed", undefined],
    ["error loading dynamically imported module: https://a/b", "chunk-failed", undefined],
    ["Importing a module script failed.", "chunk-failed", undefined],
    ["Failed to fetch", "load-failed", undefined],
    ["Load failed", "load-failed", undefined],
    ["Maximum call stack size exceeded", "too-deep", undefined],
    ["too much recursion", "too-deep", undefined],
  ])("%s", (message, problem, symbol) => {
    const described = fault(message);
    expect(described.problem).toBe(problem);
    expect(described.symbol).toBe(symbol);
  });

  it("keeps nothing of a message it doesn't know", () => {
    expect(JSON.stringify(fault("No shop for Ramesh on 98450 12345", "ShopError"))).toBe(
      '{"name":"other","frames":[]}',
    );
  });

  it.each([
    ["a computed name", "undefined is not an object (evaluating 'labels[query]')"],
    ["a number for a phone", "Cannot read properties of undefined (reading 'n98450')"],
    ["too long a name", `Cannot read properties of undefined (reading '${"a".repeat(41)}')`],
    ["a word with spaces", "Cannot read properties of undefined (reading 'mg road')"],
  ])("leaves out %s", (_, message) => {
    expect(fault(message)).toMatchObject({ problem: "read-of-undefined" });
    expect(fault(message).symbol).toBeUndefined();
  });

  it("leaves out a name the person typed, on the page or in the address", () => {
    const message = "Cannot read properties of undefined (reading 'plumber')";
    expect(fault(message).symbol).toBe("plumber");
    document.body.innerHTML = '<input value="Plumber near me" />';
    expect(fault(message).symbol).toBeUndefined();
    document.body.innerHTML = "";
    window.history.replaceState(null, "", "/en/search?q=%50lumber");
    expect(fault(message).symbol).toBeUndefined();
    window.history.replaceState(null, "", "/en/search?q=100%&r=plumber");
    expect(fault(message).symbol).toBeUndefined();
  });

  it("keeps a name that is only a word of our own in the address", () => {
    window.history.replaceState(null, "", "/en/b/meera-tailors/offers");
    const message = (name: string) => `Cannot read properties of undefined (reading '${name}')`;
    expect(fault(message("offers")).symbol).toBe("offers");
    expect(fault(message("tailors")).symbol).toBeUndefined();
  });

  it("keeps React's number, and says when the server's page differed", () => {
    expect(fault("Minified React error #418; visit https://react.dev/errors/418", "Error")).toEqual(
      { name: "Error", reactCode: 418, problem: "hydration", frames: [] },
    );
    expect(fault("Minified React error #31; visit https://react.dev", "Error")).toEqual({
      name: "Error",
      reactCode: 31,
      frames: [],
    });
  });

  it("knows a script that didn't load by its error's name", () => {
    expect(fault("anything", "ChunkLoadError")).toMatchObject({ problem: "chunk-failed" });
  });

  it("keeps the places in our own scripts only, from any engine's stack", () => {
    const stack = [
      `at a (${SITE}/_next/static/chunks/app/%5Blocale%5D/search/page-${HASH}.js:1:4821)`,
      `b@${SITE}/_next/static/chunks/1139-${HASH}.js:2:9`,
      `at h (${SITE}/_next/static/chunks/app/(console)/provider/page-${HASH}.js:1:77)`,
      `at c (${SITE}/_next/static/chunks/Ramesh.js:1:1)`,
      `at d (${SITE}/en/b/meera-98450:1:1)`,
      `at e (https://evil.example/_next/static/chunks/1139-${HASH}.js:1:1)`,
      `at f (${SITE}/_next/static/chunks/%E0%A4%A.js:1:1)`,
      "at g (chrome-extension://abc/content.js:1:1)",
    ].join("\n");
    expect(fault("x", "TypeError", stack).frames).toEqual([
      { file: `chunks/app/[locale]/search/page-${HASH}.js`, line: 1, column: 4821 },
      { file: `chunks/1139-${HASH}.js`, line: 2, column: 9 },
      { file: `chunks/app/(console)/provider/page-${HASH}.js`, line: 1, column: 77 },
    ]);
  });

  it("keeps ten places at most", () => {
    const line = `at a (${SITE}/_next/static/chunks/1139-${HASH}.js:1:1)\n`;
    expect(fault("x", "TypeError", line.repeat(12)).frames).toHaveLength(10);
  });

  it("says only that something else was thrown", () => {
    expect(describeFault("98450 12345", [])).toEqual({ name: "other", frames: [] });
    const bare = new Error("x");
    bare.stack = undefined;
    expect(describeFault(bare, []).frames).toEqual([]);
  });
});
