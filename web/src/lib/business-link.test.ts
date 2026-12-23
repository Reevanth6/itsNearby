import { afterEach, describe, expect, it, vi } from "vitest";
import { readBusinessLink } from "./business-link";

// ST-066 design §4 (A-4): the business a not-listed offer's page may link to.
afterEach(() => {
  vi.unstubAllGlobals();
});
const answer = (status: number, body: unknown) =>
  vi.stubGlobal(
    "fetch",
    vi.fn(async () => new Response(JSON.stringify(body), { status })),
  );
const read = (locale: "en" | "kn" = "en") =>
  readBusinessLink("b/1", locale, new AbortController().signal);

describe("a public business to link to", () => {
  it("has its name in the page's language and a slug that is one", async () => {
    const branch = { name: "Sharma", nameKn: "ಶರ್ಮಾ", slug: "sharma" };
    answer(200, branch);
    expect(await read()).toEqual({ id: "b/1", slug: "sharma", name: "Sharma" });
    expect(await read("kn")).toMatchObject({ name: "ಶರ್ಮಾ" });
    expect(vi.mocked(fetch).mock.calls[0][0]).toMatch(/\/v1\/branches\/b%2F1\?lang=en$/);
    answer(200, { name: "Sharma", nameKn: null, slug: "../x" });
    expect(await read("kn")).toEqual({ id: "b/1", slug: null, name: "Sharma" });
  });

  it.each([
    ["Lakshmi Stores", "Jayanagar", "Lakshmi Stores – Jayanagar"],
    ["Lakshmi Stores", "Lakshmi Stores Jayanagar", "Lakshmi Stores Jayanagar"],
    ["Lakshmi Stores", "lakshmi", "Lakshmi Stores"],
  ])("W2-U7: %s and its branch %s are %s", async (businessName, name, said) => {
    answer(200, { name, businessName });
    expect((await read())?.name).toBe(said);
  });

  it.each([
    [404, {}],
    [200, null],
    [200, { slug: "x" }],
  ])("is none for %i %j", async (status, body) => {
    answer(status, body);
    expect(await read()).toBeNull();
  });

  it("is none when the API can't be reached", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("offline")));
    expect(await read()).toBeNull();
  });
});
