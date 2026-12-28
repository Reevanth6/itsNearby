import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError, type Session } from "@/lib/auth";
import {
  clearGuestRecentSearches,
  clearRecentSearches,
  guestRecentSearches,
  MAX_GUEST_RECENT_SEARCHES,
  recentSearches,
  rememberGuestSearch,
  removeRecentSearch,
  singleSpaced,
} from "./recent-searches";

// ST-033 (ENG-02, DEC-020, SCR-MC-03/04): a guest's recent searches stay on this device; a
// signed-in user's are the account's (API-30.7).

const auth = vi.hoisted(() => ({
  session: { status: "guest", user: null } as unknown,
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
  sendWithSession: vi.fn<(path: string, method: string) => Promise<Response>>(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  getSession: () => auth.session,
  getWithSession: auth.getWithSession,
  sendWithSession: auth.sendWithSession,
}));

const STORAGE_KEY = "itsnearby.recentSearches";
const signedIn: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

function kept(): unknown {
  return JSON.parse(localStorage.getItem(STORAGE_KEY)!);
}

function keep(value: unknown): void {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(value));
}

function blockStorage(method: "getItem" | "setItem" | "removeItem"): void {
  vi.spyOn(Storage.prototype, method).mockImplementation(() => {
    throw new DOMException("Blocked", "SecurityError");
  });
}

beforeEach(() => {
  localStorage.clear();
  auth.session = { status: "guest", user: null };
});

describe("removing one (SCR-MC-03, ST-119)", () => {
  const searchedAt = "2026-12-08T09:00:00Z";

  it("takes a guest's off this device, and leaves the others as they were", async () => {
    keep({
      version: 1,
      items: ["fan", "tap repair", "pipes"].map((text) => ({ text, searchedAt })),
    });

    await removeRecentSearch({ text: "Tap Repair", searchedAt });

    expect(guestRecentSearches().map((recent) => recent.text)).toEqual(["fan", "pipes"]);
    expect(auth.sendWithSession).not.toHaveBeenCalled();
  });

  it("asks the API to remove an account's entry", async () => {
    auth.sendWithSession.mockResolvedValueOnce(new Response(null, { status: 204 }));

    await removeRecentSearch({ id: "h-1", text: "fan", searchedAt });

    expect(auth.sendWithSession).toHaveBeenCalledWith("/v1/me/search-history/h-1", "DELETE");
  });

  it.each([
    ["one the account no longer has is gone, as was asked", 404, "resolves"],
    ["any other refusal is a failure", 503, "rejects"],
  ] as const)("%s", async (_, status, outcome) => {
    auth.sendWithSession.mockRejectedValueOnce(new ApiError(status, "code", null));

    const removal = removeRecentSearch({ id: "h-1", text: "fan", searchedAt });

    await (outcome === "resolves"
      ? expect(removal).resolves.toBeUndefined()
      : expect(removal).rejects.toThrow());
  });
});

describe("a guest's recent searches on this device (ARC-07.2)", () => {
  it("keeps the newest first, once per text whatever its case, with spaces collapsed", () => {
    rememberGuestSearch("plumber", new Date("2026-12-08T09:00:00Z"));
    rememberGuestSearch("  tap   repair ", new Date("2026-12-08T10:00:00Z"));
    rememberGuestSearch("PLUMBER", new Date("2026-12-08T11:00:00Z"));

    expect(guestRecentSearches()).toEqual([
      { text: "PLUMBER", searchedAt: "2026-12-08T11:00:00.000Z" },
      { text: "tap repair", searchedAt: "2026-12-08T10:00:00.000Z" },
    ]);
    expect(kept()).toMatchObject({ version: 1 });
  });

  it("keeps nothing for an empty search", () => {
    rememberGuestSearch("   ");

    expect(localStorage.getItem(STORAGE_KEY)).toBeNull();
  });

  it(`keeps at most ${MAX_GUEST_RECENT_SEARCHES}`, () => {
    for (let index = 0; index <= MAX_GUEST_RECENT_SEARCHES; index++)
      rememberGuestSearch(`search ${index}`);

    const recents = guestRecentSearches();
    expect(recents).toHaveLength(MAX_GUEST_RECENT_SEARCHES);
    expect(recents[0].text).toBe(`search ${MAX_GUEST_RECENT_SEARCHES}`);
  });

  it.each([
    ["nothing", undefined],
    ["not JSON", "{"],
    ["another version", JSON.stringify({ version: 2, items: [] })],
    ["no list", JSON.stringify({ version: 1, items: "plumber" })],
  ])("reads none from %s", (_case, value) => {
    if (value !== undefined) localStorage.setItem(STORAGE_KEY, value);

    expect(guestRecentSearches()).toEqual([]);
  });

  it("skips entries of another shape and reads at most the kept number", () => {
    const valid = { text: "plumber", searchedAt: "2026-12-08T09:00:00Z" };
    keep({
      version: 1,
      items: [
        null,
        "plumber",
        { text: " ", searchedAt: valid.searchedAt },
        { text: 7, searchedAt: valid.searchedAt },
        { text: "tap" },
        ...Array.from({ length: MAX_GUEST_RECENT_SEARCHES + 1 }, () => valid),
      ],
    });

    expect(guestRecentSearches()).toEqual(Array(MAX_GUEST_RECENT_SEARCHES).fill(valid));
  });

  it("reads none and keeps none when storage is blocked, and says why it kept none", () => {
    blockStorage("getItem");
    blockStorage("setItem");
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});

    rememberGuestSearch("plumber");

    expect(guestRecentSearches()).toEqual([]);
    expect(warn).toHaveBeenCalledWith(
      "Recent searches could not be kept on this device",
      expect.any(DOMException),
    );
  });

  it("clears them, and clearing blocked storage does nothing", () => {
    rememberGuestSearch("plumber");

    clearGuestRecentSearches();
    blockStorage("removeItem");
    clearGuestRecentSearches();

    expect(guestRecentSearches()).toEqual([]);
  });
});

describe("the recent searches to show (SCR-MC-03/04)", () => {
  it("are this device's for a guest, and the session not yet known", async () => {
    rememberGuestSearch("plumber", new Date("2026-12-08T09:00:00Z"));
    const expected = [{ text: "plumber", searchedAt: "2026-12-08T09:00:00.000Z" }];

    expect(await recentSearches()).toEqual(expected);
    auth.session = { status: "unknown", user: null };
    expect(await recentSearches()).toEqual(expected);
    expect(auth.getWithSession).not.toHaveBeenCalled();
  });

  it("are the account's when signed in (API-30.7)", async () => {
    auth.session = signedIn;
    rememberGuestSearch("on this device");
    auth.getWithSession.mockResolvedValueOnce(
      Response.json({
        items: [{ id: "h-1", queryText: "plumber", searchedAt: "2026-12-08T09:00:00Z" }],
      }),
    );

    expect(await recentSearches()).toEqual([
      { id: "h-1", text: "plumber", searchedAt: "2026-12-08T09:00:00Z" },
    ]);
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/me/search-history");
  });

  it("are none when the API can't be reached or answers a page", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    auth.session = signedIn;
    auth.getWithSession
      .mockRejectedValueOnce(new ApiError(0, "network", null))
      .mockResolvedValueOnce(new Response("<html>"));

    expect(await recentSearches()).toEqual([]);
    expect(await recentSearches()).toEqual([]);
    expect(warn).not.toHaveBeenCalled();
    warn.mockRestore();
  });

  it.each([
    ["a text", "plumber"],
    ["null", null],
    ["no items", {}],
    ["items that aren't a list", { items: "plumber" }],
    ["a null item", { items: [null] }],
    [
      "a text that isn't one",
      { items: [{ id: "h-1", queryText: 7, searchedAt: "2026-12-08T09:00:00Z" }] },
    ],
    ["no time", { items: [{ id: "h-1", queryText: "plumber" }] }],
    ["no id", { items: [{ queryText: "plumber", searchedAt: "2026-12-08T09:00:00Z" }] }],
  ])("are none for an answer with %s, which is warned about (CS-17)", async (_case, body) => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    auth.session = signedIn;
    auth.getWithSession.mockResolvedValueOnce(Response.json(body));

    expect(await recentSearches()).toEqual([]);
    // Without the answer: it is the user's searches.
    expect(warn).toHaveBeenCalledWith("Search history answer could not be read");
    warn.mockRestore();
  });
});

describe("clearing recent searches", () => {
  it("clears this device's for a guest", async () => {
    rememberGuestSearch("plumber");

    await clearRecentSearches();

    expect(guestRecentSearches()).toEqual([]);
    expect(auth.sendWithSession).not.toHaveBeenCalled();
  });

  it("clears the account's when signed in (API-30.7 DELETE), and fails when the API does", async () => {
    auth.session = signedIn;
    auth.sendWithSession
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockRejectedValueOnce(new ApiError(0, "network", null));

    await clearRecentSearches();
    await expect(clearRecentSearches()).rejects.toBeInstanceOf(ApiError);

    expect(auth.sendWithSession).toHaveBeenCalledWith("/v1/me/search-history", "DELETE");
  });
});

describe("single spacing", () => {
  it("trims and collapses every kind of space", () => {
    expect(singleSpaced(" \tplumber \n hsr  ")).toBe("plumber hsr");
  });
});
