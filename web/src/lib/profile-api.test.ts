import { beforeEach, describe, expect, it, vi } from "vitest";
import { serviceArea, storefront } from "@/test/profile";
import { namesOf } from "./profile-names";

// ST-042 (design §2-§3, API-21.1): the profile's guest read and its names.
const guestRead = vi.hoisted(() => vi.fn());
vi.mock("@/lib/server-api", () => ({ guestRead }));

const { branchTag, categoryName, getPublicBranch, isBusinessClosed } =
  await import("./profile-api");

beforeEach(() => {
  guestRead.mockReset().mockResolvedValue({ status: "notFound" });
});

describe("the profile's guest read", () => {
  it("reads API-21.1 in the page language, tagged by branch", async () => {
    expect(await getPublicBranch("0193b000-0000-7000-8000-0000000000aa", "kn")).toEqual({
      status: "notFound",
    });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/branches/0193b000-0000-7000-8000-0000000000aa",
      params: { lang: "kn" },
      tags: ["branch:0193b000-0000-7000-8000-0000000000aa"],
      isNotFoundAnAnswer: true,
    });
    expect(branchTag("x")).toBe("branch:x");
  });
});

describe("names in the page language", () => {
  it("uses Kannada names when given, else the English ones", () => {
    expect(namesOf(storefront(), "kn")).toEqual({
      name: "ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್",
      businessName: "Sharma Hardware",
    });
    expect(namesOf(serviceArea(), "kn").name).toBe("Ravi Plumbing");
    expect(namesOf(storefront(), "en").name).toBe("Sharma Hardware");
    expect(namesOf(storefront({ businessNameKn: "ಶರ್ಮಾ" }), "kn").businessName).toBe("ಶರ್ಮಾ");
  });

  it("names a category in the page language", () => {
    const category = storefront().categories[0];

    expect(categoryName(category, "kn")).toBe("ಹಾರ್ಡ್‌ವೇರ್ ಅಂಗಡಿ");
    expect(categoryName({ ...category, nameKn: null }, "kn")).toBe("Hardware shop");
    expect(categoryName(category, "en")).toBe("Hardware shop");
  });
});

describe("a closed business (01 §4.6)", () => {
  it.each([
    ["OPERATIONAL", false],
    ["TEMPORARILY_CLOSED", true],
    ["PERMANENTLY_CLOSED", true],
  ] as const)("%s is closed: %s", (operationalStatus, expected) => {
    expect(isBusinessClosed({ operationalStatus })).toBe(expected);
  });
});
