import { beforeEach, describe, expect, it } from "vitest";
import {
  forgetOfferedCategories,
  offeredCategoryName,
  rememberOfferedCategory,
} from "./offered-categories";

// DEC-026 item 12 (UX-I18N-03): the names of the categories the results page searched itself.

const PLUMBING = "0193b000-0000-7000-8000-000000000011";
const idOf = (number: number) => `0193b000-0000-7000-8000-${String(number).padStart(12, "0")}`;

beforeEach(forgetOfferedCategories);

describe("an offered category's name", () => {
  it("is kept for its language: the other's is the server's to give", () => {
    rememberOfferedCategory("en", PLUMBING, "Plumbing");

    expect(offeredCategoryName("en", PLUMBING)).toBe("Plumbing");
    expect(offeredCategoryName("kn", PLUMBING)).toBeNull();
    expect(offeredCategoryName("en", idOf(12))).toBeNull();
  });

  it("is one of at most 50, the oldest forgotten first (CS-42)", () => {
    for (let number = 1; number <= 50; number += 1) {
      rememberOfferedCategory("en", idOf(number), `category ${number}`);
    }
    // Offered again: the newest now, so not the one to go.
    rememberOfferedCategory("en", idOf(1), "category 1");

    rememberOfferedCategory("en", idOf(51), "category 51");

    expect(offeredCategoryName("en", idOf(1))).toBe("category 1");
    expect(offeredCategoryName("en", idOf(2))).toBeNull();
    expect(offeredCategoryName("en", idOf(3))).toBe("category 3");
    expect(offeredCategoryName("en", idOf(51))).toBe("category 51");
  });

  it("is forgotten with the searches, on sign-out or another user", () => {
    rememberOfferedCategory("en", PLUMBING, "Plumbing");

    forgetOfferedCategories();

    expect(offeredCategoryName("en", PLUMBING)).toBeNull();
  });
});
