import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CategoryDetail, Lookup } from "@/lib/api";
import { useBusinessWords, useReadWords } from "./business-words";

// BUG-054, DEC-112: whose words a business's pages speak, by its categories as the Taxonomy has
// them.

type Read = Lookup<CategoryDetail>;
const api = vi.hoisted(() => ({
  getCategory: vi.fn<(id: string, lang: string) => Promise<Lookup<CategoryDetail>>>(),
}));
vi.mock("@/lib/api", () => api);

const ATTRIBUTES: Record<string, string[]> = {
  pg: ["rental_min_period", "stay_food"],
  hostel: ["rental_min_period", "stay_food"],
  bikes: ["rental_min_period"],
};
const found = (id: string) => {
  const attributes = (ATTRIBUTES[id] ?? []).map((key) => ({ key }));
  return {
    status: "found",
    value: { kind: id === "fans" ? "PRODUCT" : "SERVICE", attributes },
  } as Read;
};
/** A business in these categories, the first its primary one. */
const inCategories = (...ids: string[]) => ({ primaryCategoryId: ids[0]!, categoryIds: ids });

async function read(business: ReturnType<typeof inCategories> | null) {
  const hook = renderHook(({ shown }) => useReadWords(shown), {
    initialProps: { shown: business },
  });
  await act(async () => undefined);
  return hook;
}

beforeEach(() => {
  api.getCategory.mockReset().mockImplementation((id) => Promise.resolve(found(id)));
});

describe("useReadWords", () => {
  it.each([
    ["a PG", ["pg"], { kind: "stay", isStay: true }],
    ["a PG that is also a hostel", ["pg", "hostel"], { kind: "stay", isStay: true }],
    ["a PG that also rents bikes", ["pg", "bikes"], { kind: "rental", isStay: true }],
    ["a bike rental that also has rooms", ["bikes", "pg"], { kind: "rental", isStay: false }],
    ["a plumber", ["plumbing"], { kind: "service", isStay: false }],
    ["a shop that also repairs", ["fans", "repair"], { kind: "general", isStay: false }],
  ])("%s", async (_, ids, words) => {
    expect((await read(inCategories(...ids))).result.current).toEqual(words);
  });

  it("asks for each category once, its first one listed again or not", async () => {
    const hook = await read({ primaryCategoryId: "pg", categoryIds: ["hostel", "pg"] });
    hook.rerender({ shown: { primaryCategoryId: "pg", categoryIds: ["hostel", "pg"] } });
    await act(async () => undefined);

    expect(api.getCategory.mock.calls).toEqual([
      ["pg", "en"],
      ["hostel", "en"],
    ]);
  });

  it("says nothing special until the business and all its categories are read", async () => {
    const answers = new Map<string, (answer: Read) => void>();
    api.getCategory.mockImplementation((id) => new Promise((resolve) => answers.set(id, resolve)));
    const hook = await read(null);
    expect(api.getCategory).not.toHaveBeenCalled();
    hook.rerender({ shown: inCategories("pg", "hostel") });
    await act(async () => answers.get("pg")!(found("pg")));
    expect(hook.result.current).toEqual({ kind: "general", isStay: false });

    await act(async () => answers.get("hostel")!(found("hostel")));
    expect(hook.result.current).toEqual({ kind: "stay", isStay: true });
  });

  it("has the general words where a category can't be read, or answers another shape", async () => {
    const general = { kind: "general", isStay: false };
    api.getCategory.mockResolvedValueOnce({ status: "unavailable" } as Read);
    expect((await read(inCategories("pg"))).result.current).toEqual(general);
    api.getCategory.mockRejectedValueOnce(new Error("another shape"));
    expect((await read(inCategories("pg"))).result.current).toEqual(general);
    api.getCategory.mockResolvedValueOnce({ status: "found", value: {} } as Read);
    expect((await read(inCategories("pg"))).result.current).toEqual(general);
  });

  it("knows a PG by its first category when its second can't be read", async () => {
    api.getCategory.mockImplementation((id) =>
      id === "pg" ? Promise.resolve(found(id)) : Promise.reject(new Error("another shape")),
    );
    const words = { kind: "general", isStay: true };
    expect((await read(inCategories("pg", "hostel"))).result.current).toEqual(words);
  });

  it("drops the answer for categories the business no longer has", async () => {
    let answerPg: (answer: Read) => void = () => undefined;
    api.getCategory.mockImplementation((id) =>
      id === "pg" ? new Promise((resolve) => (answerPg = resolve)) : Promise.resolve(found(id)),
    );
    const hook = await read(inCategories("pg"));
    hook.rerender({ shown: inCategories("bikes") });
    await act(async () => undefined);
    await act(async () => answerPg(found("pg")));

    expect(hook.result.current).toEqual({ kind: "rental", isStay: false });
  });

  it("says nothing special of new categories until they are read", async () => {
    const hook = await read(inCategories("pg"));
    api.getCategory.mockReturnValue(new Promise(() => undefined));
    hook.rerender({ shown: inCategories("bikes") });
    await act(async () => undefined);

    expect(hook.result.current).toEqual({ kind: "general", isStay: false });
  });
});

describe("useBusinessWords", () => {
  it("are the general ones outside a business's pages", () => {
    expect(renderHook(() => useBusinessWords()).result.current).toEqual({
      kind: "general",
      isStay: false,
    });
  });
});
