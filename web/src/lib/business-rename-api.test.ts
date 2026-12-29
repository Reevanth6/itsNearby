import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aRename } from "@/components/admin/renames/fixtures";
import { ApiError } from "@/lib/auth";
import { decideRename, findRename, listRenames, RENAME_CONFLICTS } from "./business-rename-api";
import { reviewRefusalOf } from "./business-review-api";

// ST-053 slice b0b (§21.3): the console's client for the staff review of renames.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body: unknown,
        headers?: Record<string, string>,
      ) => Promise<Response>
    >(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  getWithSession: auth.getWithSession,
  sendWithSession: auth.sendWithSession,
}));

function json(body: unknown): Response {
  return new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" } });
}

let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("the list and the item", () => {
  it("reads the first page without a cursor, and a later one with it", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [aRename()], nextCursor: "c 1" }));
    expect(await listRenames(null)).toEqual({
      status: "done",
      value: { items: [aRename()], nextCursor: "c 1" },
    });
    expect(auth.getWithSession).toHaveBeenLastCalledWith("/v1/admin/business-renames");

    await listRenames("c 1&x=1");
    expect(auth.getWithSession).toHaveBeenLastCalledWith(
      "/v1/admin/business-renames?cursor=c+1%26x%3D1",
    );
  });

  it("reads one business's rename by its escaped id, with its previous names", async () => {
    const item = aRename({
      previous: { displayName: "Meera", displayNameKn: null, replacedAt: "2026-11-01T00:00:00Z" },
    });
    auth.getWithSession.mockResolvedValue(json(item));
    expect(await findRename("a/b")).toEqual({ status: "done", value: item });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/business-renames/a%2Fb");
  });

  it.each([
    ["no pending names", { ...aRename(), pending: null }],
    [
      "a previous name without its time",
      { ...aRename(), previous: { displayName: "Meera", displayNameKn: null } },
    ],
    ["a locality that is not text", { ...aRename(), localities: [1] }],
    ["a category list that is not a list", { ...aRename(), categories: "Tailoring" }],
    ["a count that is not a number", { ...aRename(), branchCount: "2" }],
    [
      "a Kannada name that is not text",
      { ...aRename(), current: { displayName: "M", displayNameKn: 1 } },
    ],
  ])("shows an answer with %s as unavailable, and warns", async (_, item) => {
    auth.getWithSession.mockResolvedValue(json({ items: [item], nextCursor: null }));
    expect(await listRenames(null)).toEqual({ status: "refused", refusal: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Business rename answer could not be read");
  });

  it("shows a page whose cursor is not text as unavailable", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [], nextCursor: 3 }));
    expect(await listRenames(null)).toEqual({ status: "refused", refusal: "unavailable" });
  });
});

describe("the decision", () => {
  it("sends the request time it read, the trimmed note and the key", async () => {
    auth.sendWithSession.mockResolvedValue(json({ businessId: "business-1", version: 7 }));
    const outcome = await decideRename(aRename(), "key-1", {
      decision: "REJECT",
      reasonCode: "MISLEADING",
      note: "  Another shop's name.  ",
    });
    expect(outcome).toEqual({ status: "done", value: { businessId: "business-1", version: 7 } });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/business-renames/business-1/decision",
      "POST",
      {
        decision: "REJECT",
        reasonCode: "MISLEADING",
        note: "Another shop's name.",
        requestedAt: "2026-12-19T04:30:00.123456+00:00",
      },
      { "Idempotency-Key": "key-1" },
    );
  });

  it("sends an empty note as none", async () => {
    auth.sendWithSession.mockResolvedValue(json({ businessId: "business-1", version: 7 }));
    await decideRename(aRename(), "key-1", {
      decision: "APPROVE",
      reasonCode: "MINOR_CHANGE",
      note: " ",
    });
    expect(auth.sendWithSession.mock.calls[0][2]).toMatchObject({ note: null });
  });

  it("shows a saved answer of another shape as unavailable", async () => {
    auth.sendWithSession.mockResolvedValue(json({ businessId: "business-1" }));
    expect(
      await decideRename(aRename(), "key-1", {
        decision: "APPROVE",
        reasonCode: "MINOR_CHANGE",
        note: "",
      }),
    ).toEqual({ status: "refused", refusal: "unavailable" });
  });
});

describe("the refusals", () => {
  const refusalOf = (error: unknown) => reviewRefusalOf(error, RENAME_CONFLICTS);

  it("reads 409 as changed, except rename_dropped, which reads as not-found", async () => {
    expect(refusalOf(new ApiError(409, "conflict", null))).toBe("changed");
    auth.getWithSession.mockRejectedValue(new ApiError(409, "rename_dropped", null));
    expect(await findRename("a")).toEqual({ status: "refused", refusal: "not-found" });
    // A code of a name's review says nothing of a website's.
    expect(reviewRefusalOf(new ApiError(409, "rename_dropped", null))).toBe("changed");
  });

  it("reads the rest as the branch checks do", () => {
    expect(refusalOf(new ApiError(403, "conflict_of_interest", null))).toBe("conflict-of-interest");
    expect(refusalOf(new ApiError(404, "not_found", null))).toBe("not-found");
    expect(refusalOf(new Error("network"))).toBe("unavailable");
  });
});
