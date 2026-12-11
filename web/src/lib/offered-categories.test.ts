import { beforeEach, describe, expect, it, vi } from "vitest";

// DEC-026 item 12 (UX-I18N-03): the names of the categories the results page searched itself.

const PLUMBING = "0193b000-0000-7000-8000-000000000011";
const idOf = (number: number) => `0193b000-0000-7000-8000-${String(number).padStart(12, "0")}`;

/** The store as a new tab has it: it lives as long as its module. */
let store: typeof import("./offered-categories");
beforeEach(async () => {
  vi.resetModules();
  store = await import("./offered-categories");
});

describe("an offered category's name", () => {
  it("is kept for its language: the other's is the server's to give", () => {
    store.rememberOfferedCategory("en", PLUMBING, "Plumbing");

    expect(store.offeredCategoryName("en", PLUMBING)).toBe("Plumbing");
    expect(store.offeredCategoryName("kn", PLUMBING)).toBeNull();
    expect(store.offeredCategoryName("en", idOf(12))).toBeNull();
  });

  it("is one of at most 50, the oldest forgotten first (CS-42)", () => {
    for (let number = 1; number <= 50; number += 1) {
      store.rememberOfferedCategory("en", idOf(number), `category ${number}`);
    }
    // Offered again: the newest now, so not the one to go.
    store.rememberOfferedCategory("en", idOf(1), "category 1");

    store.rememberOfferedCategory("en", idOf(51), "category 51");

    expect(store.offeredCategoryName("en", idOf(1))).toBe("category 1");
    expect(store.offeredCategoryName("en", idOf(2))).toBeNull();
    expect(store.offeredCategoryName("en", idOf(3))).toBe("category 3");
    expect(store.offeredCategoryName("en", idOf(51))).toBe("category 51");
  });
});
