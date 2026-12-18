// @vitest-environment node
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// ST-051 slice 4c (design §22.4, §22.6; security S-8, S-12): the profile refresh hook.
const revalidateTag = vi.fn();
vi.mock("next/cache", () => ({ revalidateTag: (tag: string) => revalidateTag(tag) }));

const { POST } = await import("./route");
const { MAXIMUM_BODY_BYTES, resetConfigurationLog } = await import("@/lib/revalidate");

const SECRET = "s".repeat(32);
const BRANCH_ID = "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";

function call(init: { authorization?: string; body?: BodyInit | null }): Promise<Response> {
  const headers = new Headers();
  if (init.authorization !== undefined) headers.set("authorization", init.authorization);
  return POST(
    new Request("http://web.internal/api/revalidate", {
      method: "POST",
      headers,
      body: init.body === undefined ? JSON.stringify({ branchId: BRANCH_ID }) : init.body,
      duplex: "half",
    } as RequestInit),
  );
}

beforeEach(() => {
  revalidateTag.mockReset();
  resetConfigurationLog();
  vi.stubEnv("REVALIDATE_SECRET", SECRET);
});

afterEach(() => {
  vi.unstubAllEnvs();
});

describe("POST /api/revalidate", () => {
  it("refreshes the branch's tag and answers 204, not to be cached (S-8)", async () => {
    const response = await call({ authorization: `Bearer ${SECRET}` });

    expect(response.status).toBe(204);
    expect(response.headers.get("cache-control")).toBe("no-store");
    expect(revalidateTag).toHaveBeenCalledExactlyOnceWith(`branch:${BRANCH_ID}`);
  });

  it("lower-cases the branch id, as the profile page tags it", async () => {
    await call({
      authorization: `Bearer ${SECRET}`,
      body: JSON.stringify({ branchId: BRANCH_ID.toUpperCase() }),
    });

    expect(revalidateTag).toHaveBeenCalledWith(`branch:${BRANCH_ID}`);
  });

  it.each([
    ["missing", undefined],
    ["wrong", `Bearer ${"t".repeat(32)}`],
    ["without the scheme", SECRET],
    ["longer", `Bearer ${SECRET}x`],
  ])("refuses a %s header with 401 before reading the body", async (_case, authorization) => {
    const body = new ReadableStream({
      pull() {
        throw new Error("the body was read");
      },
    });

    const response = await call({ authorization, body });

    expect(response.status).toBe(401);
    expect(response.headers.get("cache-control")).toBe("no-store");
    expect(await response.text()).toBe("");
    expect(revalidateTag).not.toHaveBeenCalled();
  });

  it.each([
    ["missing", undefined],
    ["short", "s".repeat(31)],
  ])(
    "refuses every call with 401 when the secret is %s, logging the configuration once",
    async (_case, secret) => {
      if (secret === undefined) vi.stubEnv("REVALIDATE_SECRET", undefined);
      else vi.stubEnv("REVALIDATE_SECRET", secret);
      const error = vi.spyOn(console, "error").mockImplementation(() => {});

      const first = await call({ authorization: `Bearer ${secret ?? ""}` });
      const second = await call({ authorization: `Bearer ${secret ?? ""}` });

      expect([first.status, second.status]).toEqual([401, 401]);
      expect(revalidateTag).not.toHaveBeenCalled();
      expect(error).toHaveBeenCalledOnce();
      expect(String(error.mock.calls[0][0])).not.toContain("s".repeat(31));
    },
  );

  it.each([
    ["not JSON", "{"],
    ["JSON null", "null"],
    ["a number", "42"],
    ["no branch id", "{}"],
    ["a branch id that is no UUID", JSON.stringify({ branchId: "branch-1" })],
    ["a branch id that is no string", JSON.stringify({ branchId: 7 })],
    ["an empty body", null],
  ])("answers 400 for %s", async (_case, body) => {
    const response = await call({ authorization: `Bearer ${SECRET}`, body });

    expect(response.status).toBe(400);
    expect(response.headers.get("cache-control")).toBe("no-store");
    expect(revalidateTag).not.toHaveBeenCalled();
  });

  it("reads at most 1 KiB of body and stops there (S-12)", async () => {
    let pulls = 0;
    const body = new ReadableStream<Uint8Array>({
      pull(controller) {
        pulls += 1;
        controller.enqueue(new Uint8Array(512).fill(0x20));
      },
    });

    const response = await call({ authorization: `Bearer ${SECRET}`, body });

    expect(response.status).toBe(400);
    expect(pulls).toBeLessThanOrEqual(MAXIMUM_BODY_BYTES / 512 + 2);
    expect(revalidateTag).not.toHaveBeenCalled();
  });

  it("accepts a body of exactly 1 KiB", async () => {
    const json = JSON.stringify({ branchId: BRANCH_ID });
    const body = json + " ".repeat(MAXIMUM_BODY_BYTES - json.length);

    const response = await call({ authorization: `Bearer ${SECRET}`, body });

    expect(response.status).toBe(204);
  });
});
