import { describe, expect, it } from "vitest";
import { branchSegment, parseBranchSegment, profilePath } from "./branch-path";

// ST-042: the profile's path segment (design §2, UX-WEB-02).
const id = "0193b000-0000-7000-8000-0000000000aa";

describe("branch path", () => {
  it("puts the business slug before the branch id", () => {
    expect(branchSegment(id, "sharma-plumbing")).toBe(`sharma-plumbing-${id}`);
    expect(profilePath("kn", id, "sharma-plumbing")).toBe(`/kn/b/sharma-plumbing-${id}`);
  });

  it.each([null, undefined, ""])("uses the id alone without a slug (%j)", (slug) => {
    expect(branchSegment(id, slug)).toBe(id);
    expect(profilePath("en", id, slug)).toBe(`/en/b/${id}`);
  });

  it("reads the slug and the id, the id in lower case", () => {
    expect(parseBranchSegment(`sharma-plumbing-${id}`)).toEqual({ id, slug: "sharma-plumbing" });
    expect(parseBranchSegment(`a-${id.toUpperCase()}`)).toEqual({ id, slug: "a" });
  });

  it("reads an id alone", () => {
    expect(parseBranchSegment(id)).toEqual({ id, slug: null });
  });

  it.each([
    ["no uuid at the end", "sharma-plumbing"],
    ["a uuid not at the end", `${id}-sharma`],
    ["no hyphen before the uuid", `sharma${id}`],
    ["a hyphen and no slug", `-${id}`],
    ["empty", ""],
  ])("refuses %s", (_label, segment) => {
    expect(parseBranchSegment(segment)).toBeNull();
  });
});
