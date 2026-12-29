import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aClaim } from "@/components/provider/claim-fixtures";
import { ApiError } from "@/lib/auth";
import { deleteListingDraft, keepListingDraft, readClaim } from "./claims-api";

// ST-119 slice 7: the claimant's private draft of the listing they claim (API-40.21b, DEC-105).

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body?: unknown,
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

const words = { displayName: "Lakshmi", description: null, website: "https://lakshmi.in" };
const keptDraft = { ...words, keptAt: "2026-12-28T05:40:00Z", version: 3 };

// Every write names its person (security S-48).
const guard = { signal: new AbortController().signal, userId: "u-1" };

let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("a listing's draft", () => {
  it("reads a claim's draft of the listing, kept or only started from it", async () => {
    const started = aClaim({ listingDraft: { ...words, description: "Rice", website: null } });
    const kept = aClaim({ listingDraft: keptDraft });
    auth.getWithSession.mockResolvedValueOnce(json(started)).mockResolvedValueOnce(json(kept));
    expect(await readClaim("c")).toEqual({ status: "found", value: started });
    expect(await readClaim("c")).toEqual({ status: "found", value: kept });
  });

  it.each([
    [null],
    [{ ...keptDraft, displayName: null }],
    [{ ...keptDraft, description: 1 }],
    [{ ...keptDraft, website: undefined }],
    [{ ...keptDraft, keptAt: 5 }],
    [{ ...keptDraft, version: "3" }],
  ])("warns and is unavailable for a claim with the draft %j", async (listingDraft) => {
    auth.getWithSession.mockResolvedValue(json({ ...aClaim(), listingDraft }));
    expect(await readClaim("c")).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Provider answer could not be read");
  });

  it.each([
    ["the first one, naming no version", null, undefined],
    ["over the version read", 3, { "If-Match": '"3"' }],
  ])("keeps a listing's draft: %s", async (_, version, headers) => {
    auth.sendWithSession.mockResolvedValue(json(keptDraft));
    expect(await keepListingDraft("c/1", words, version, guard)).toEqual({
      status: "found",
      value: keptDraft,
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/claims/c%2F1/listing-draft",
      "PUT",
      words,
      headers,
      guard,
    );
  });

  it("is unavailable for a kept draft of another shape", async () => {
    auth.sendWithSession.mockResolvedValue(json({ ...keptDraft, displayName: undefined }));
    expect(await keepListingDraft("c", words, null, guard)).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Provider answer could not be read");
  });

  it("throws a listing's draft away; one whose claim is gone went with it", async () => {
    auth.sendWithSession.mockResolvedValueOnce(new Response(null, { status: 204 }));
    expect(await deleteListingDraft("c/1", guard)).toEqual({ status: "found", value: true });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/claims/c%2F1/listing-draft",
      "DELETE",
      undefined,
      undefined,
      guard,
    );
    auth.sendWithSession.mockRejectedValueOnce(new ApiError(404, "not_found", null));
    expect(await deleteListingDraft("c", guard)).toEqual({ status: "found", value: true });
    auth.sendWithSession.mockRejectedValueOnce(new ApiError(0, "network", null));
    expect(await deleteListingDraft("c", guard)).toEqual({ status: "offline" });
  });
});
