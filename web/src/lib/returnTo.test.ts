import { describe, expect, it } from "vitest";
import { safeReturnTo, signInHref } from "./returnTo";

describe("return to after sign-in (ADR-12, SCR-MC-18)", () => {
  it.each([
    ["/en/b/ravi-plumbing-ab12?action=call", "/en/b/ravi-plumbing-ab12?action=call"],
    ["/kn/search?q=plumber#results", "/kn/search?q=plumber#results"],
    ["/en", "/en"],
  ])("keeps the site path %j, query included", (value, expected) => {
    expect(safeReturnTo(value, "en")).toBe(expected);
  });

  it.each([
    ["missing", undefined],
    ["repeated", ["/en/a", "/en/b"]],
    ["empty", ""],
    ["another site", "https://evil.example/"],
    ["protocol-relative", "//evil.example/path"],
    ["backslash", "/\\evil.example"],
    ["tab inside the slashes", "/\t/evil.example"],
    ["dot segment collapsing to //", "/..//evil.example"],
    ["single-dot segment collapsing to //", "/.//evil.example/path?x=1"],
    ["encoded dots collapsing to //", "/%2e%2e//evil.example"],
    ["javascript", "javascript:alert(1)"],
    ["two slashes alone", "//"],
    ["host that doesn't parse", "//["],
    ["port that isn't one", "//evil.example:port/"],
    ["relative", "en/search"],
    ["the sign-in page itself", "/kn/signin?returnTo=%2Fkn"],
    ["a page under sign-in", "/en/signin/extra"],
    ["the bare sign-in path", "/signin?returnTo=%2Fkn"],
  ])("goes home for a %s value", (_case, value) => {
    expect(safeReturnTo(value, "kn")).toBe("/kn");
  });

  it("does not mistake a page that merely starts with 'signin' for the sign-in page", () => {
    expect(safeReturnTo("/en/signing-up", "en")).toBe("/en/signing-up");
  });

  it("links to sign-in with the page to come back to", () => {
    expect(signInHref("kn", "/kn/b/ravi?action=call")).toBe(
      "/kn/signin?returnTo=%2Fkn%2Fb%2Fravi%3Faction%3Dcall",
    );
  });
});
