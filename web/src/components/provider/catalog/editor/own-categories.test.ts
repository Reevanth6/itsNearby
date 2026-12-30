import { beforeEach, describe, expect, it, vi } from "vitest";
import { readOwnCategories } from "./own-categories";

// ST-053 slice e2 (design §41.10 "The picker"): a business's own category is a leaf when its
// `?parentId=` read is empty; a hidden one is left out; any read that fails fails the list.

const api = vi.hoisted(() => ({ getCategories: vi.fn() }));
vi.mock("@/lib/api", () => api);
const facts = vi.hoisted(() => ({ readCategoryFacts: vi.fn() }));
vi.mock("@/lib/catalog-categories", () => facts);

beforeEach(() => {
  facts.readCategoryFacts
    .mockReset()
    .mockImplementation((id: string) =>
      Promise.resolve(
        id === "gone"
          ? { status: "gone" }
          : { status: "found", name: id, takesOffers: true, kind: "general" },
      ),
    );
  api.getCategories.mockReset().mockImplementation((_: string, filter: { parentId: string }) =>
    Promise.resolve({
      status: "found",
      value: filter.parentId === "home" ? [{ id: "lamps" }] : [],
    }),
  );
});

describe("readOwnCategories", () => {
  it("reads each id once and says which open more specific ones", async () => {
    expect(await readOwnCategories(["home", "fans", "home", "gone"], "kn")).toEqual({
      status: "found",
      rows: [
        { id: "home", name: "home", hasChildren: true, cluster: null },
        { id: "fans", name: "fans", hasChildren: false, cluster: null },
      ],
    });
    expect(facts.readCategoryFacts).toHaveBeenCalledTimes(3);
    expect(api.getCategories).toHaveBeenCalledWith("kn", { parentId: "fans" });
  });

  it.each([
    ["its name", () => facts.readCategoryFacts.mockResolvedValueOnce({ status: "unavailable" })],
    ["its children", () => api.getCategories.mockResolvedValueOnce({ status: "notFound" })],
  ])("fails the list when %s can't be read", async (_, fail) => {
    fail();
    expect(await readOwnCategories(["fans", "home"], "en")).toEqual({ status: "unavailable" });
  });
});
