import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CategoryDetail, Lookup } from "@/lib/api";
import { useIsStay } from "./use-is-stay";

// ST-114: whether a business is a place to stay, by its first category.

const api = vi.hoisted(() => ({
  getCategory: vi.fn<(id: string, lang: string) => Promise<Lookup<CategoryDetail>>>(),
}));
vi.mock("@/lib/api", () => api);

const with_ = (...keys: string[]) =>
  ({ status: "found", value: { attributes: keys.map((key) => ({ key })) } }) as never;
const read = async (id = "pg") => {
  const hook = renderHook(({ categoryId }) => useIsStay(categoryId), {
    initialProps: { categoryId: id },
  });
  await act(async () => undefined);
  return hook;
};

beforeEach(() => {
  api.getCategory.mockReset();
});

describe("useIsStay", () => {
  it("is so for a category that says whether food is included", async () => {
    api.getCategory.mockResolvedValue(with_("rental_min_period", "stay_food"));
    expect((await read()).result.current).toBe(true);
  });

  it("isn't for another, nor for one that can't be read", async () => {
    api.getCategory.mockResolvedValueOnce(with_("rental_min_period"));
    expect((await read()).result.current).toBe(false);
    api.getCategory.mockResolvedValueOnce({ status: "unavailable" });
    expect((await read()).result.current).toBe(false);
    api.getCategory.mockRejectedValueOnce(new Error("another shape"));
    expect((await read()).result.current).toBe(false);
  });

  it("drops the answer for a category it no longer asks about", async () => {
    let answerPg: (answer: never) => void = () => undefined;
    api.getCategory.mockImplementation((id) =>
      id === "pg"
        ? new Promise((resolve) => (answerPg = resolve as never))
        : Promise.resolve(with_("rental_min_period")),
    );
    const hook = await read("pg");
    hook.rerender({ categoryId: "bikes" });
    await act(async () => answerPg(with_("stay_food")));
    expect(hook.result.current).toBe(false);
  });

  it("says nothing of a new category until it is read", async () => {
    api.getCategory.mockImplementation((id) =>
      id === "pg" ? Promise.resolve(with_("stay_food")) : new Promise(() => undefined),
    );
    const hook = await read("pg");
    expect(hook.result.current).toBe(true);
    hook.rerender({ categoryId: "bikes" });
    await act(async () => undefined);
    expect(hook.result.current).toBe(false);
  });
});
