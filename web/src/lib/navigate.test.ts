import { describe, expect, it } from "vitest";
import { openExternal } from "./navigate";

// ST-042 (design §4): the dialer or maps link replaces the page (jsdom follows only a hash).
describe("leaving for another app", () => {
  it("navigates the page to the link", () => {
    openExternal("#dialed");

    expect(window.location.hash).toBe("#dialed");
  });
});
