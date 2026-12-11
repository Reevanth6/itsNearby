// @vitest-environment node
import { describe, expect, it } from "vitest";

// ST-035: `results-history.ts` is also loaded where the page is rendered on the server.

describe("the results page's history on the server", () => {
  it("loads without a window, and still takes and drops a listener", async () => {
    const history = await import("./results-history");

    expect(typeof window).toBe("undefined");
    expect(history.subscribeToEntry(() => {})()).toBe(true);
  });
});
