import { describe, expect, it } from "vitest";
import { isSlug } from "./slug";

// ST-042 (UX-WEB-02, migrations 0043/0044): only a slug goes into a path or a request.
describe("a slug", () => {
  it("is lowercase ASCII words joined by single hyphens", () => {
    expect(isSlug("plumbing")).toBe(true);
    expect(isSlug("beguru-2")).toBe(true);
    for (const value of ["Plumbing", "a/../b", "-a", "a-", "a--b", "", "ಪ್ಲಂಬಿಂಗ್", 7, undefined]) {
      expect(isSlug(value)).toBe(false);
    }
  });
});
