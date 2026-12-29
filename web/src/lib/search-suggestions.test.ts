import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import {
  fetchSuggestions,
  isLongEnough,
  localeOfText,
  matchingRecentSearches,
  NO_SUGGESTIONS,
  withRecentSearches,
  type Suggestion,
  type Suggestions,
} from "./search-suggestions";

// ST-033 (SRCH-01.2, SRCH-02.1, DEC-020): suggestions as the user types, and a guest's recent
// searches on this device matched the way the API matches an account's.

const auth = vi.hoisted(() => ({
  session: { status: "guest", user: null } as Session,
  token: null as string | null,
}));
vi.mock("@/lib/auth", () => ({
  getSession: () => auth.session,
  accessToken: () => Promise.resolve(auth.token),
}));

// The time limit is the test's, to end when it chooses.
const limit = vi.hoisted(() => ({ controller: new AbortController(), ms: 0 }));
vi.mock("@/lib/timeout", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/timeout")>()),
  timeoutSignal: (ms: number) => {
    limit.ms = ms;
    return limit.controller.signal;
  },
}));

const API = "http://localhost:5080";
const signedIn: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

const plumbing: Suggestion = { text: "Plumbing", kind: "CATEGORY", id: "cat-1", locale: "en" };
const philips: Suggestion = { text: "Philips", kind: "BRAND", id: null, locale: "en" };
const answer: Suggestions = { suggestions: [plumbing, philips], didYouMean: null };

let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

function requestAt(index: number): { url: string; init: RequestInit } {
  const [url, init] = fetchMock.mock.calls[index];
  return { url: String(url), init: init! };
}

beforeEach(() => {
  auth.session = { status: "guest", user: null };
  auth.token = null;
  limit.controller = new AbortController();
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  return () => vi.unstubAllGlobals();
});

describe("when the input asks (SRCH-01.2)", () => {
  it.each([
    ["", false],
    ["   ", false],
    ["p", false],
    [" p ", false],
    ["pl", true],
    ["ನ", true],
    ["ನಲ್ಲಿ", true],
  ])("%j is long enough: %s", (text, expected) => {
    expect(isLongEnough(text)).toBe(expected);
  });

  it("counts a letter and its accent as one character", () => {
    expect(isLongEnough("é")).toBe(false);
  });
});

describe("the language of a text", () => {
  it("is kn with Kannada script, en without", () => {
    expect(localeOfText("ನಲ್ಲಿ repair")).toBe("kn");
    expect(localeOfText("nalli repair")).toBe("en");
  });
});

describe("a guest's recent searches as suggestions (ENG-02, DEC-020)", () => {
  const recents = [
    { text: "Philips trimmer", searchedAt: "2026-12-08T10:00:00Z" },
    { text: "plumber  HSR", searchedAt: "2026-12-08T09:00:00Z" },
    { text: "tap repair", searchedAt: "2026-12-08T08:00:00Z" },
    { text: "ನಲ್ಲಿ ರಿಪೇರಿ", searchedAt: "2026-12-08T07:00:00Z" },
    { text: "pipe fitting", searchedAt: "2026-12-08T06:00:00Z" },
    { text: "pressure cooker", searchedAt: "2026-12-08T05:00:00Z" },
  ];

  it("match from the start or a later word, whatever the case, newest first", () => {
    expect(matchingRecentSearches("Rep", recents).map((recent) => recent.text)).toEqual([
      "tap repair",
    ]);
    expect(matchingRecentSearches("plumber hsr", recents).map((recent) => recent.text)).toEqual([
      "plumber  HSR",
    ]);
    expect(matchingRecentSearches("ರಿಪೇ", recents)).toEqual([
      { text: "ನಲ್ಲಿ ರಿಪೇರಿ", kind: "RECENT", id: null, locale: "kn" },
    ]);
  });

  it("are at most 3", () => {
    expect(matchingRecentSearches("p", recents).map((recent) => recent.text)).toEqual([
      "Philips trimmer",
      "plumber  HSR",
      "pipe fitting",
    ]);
  });

  it("don't match inside a word", () => {
    expect(matchingRecentSearches("umber", recents)).toEqual([]);
  });

  it("come first, once per text whatever its case, at most 8 in all", () => {
    const recent: Suggestion = { text: "PLUMBING", kind: "RECENT", id: null, locale: "en" };
    const many = Array.from({ length: 8 }, (_, index) => ({
      ...philips,
      text: `Philips ${index}`,
    }));

    const merged = withRecentSearches({ suggestions: [plumbing, ...many], didYouMean: plumbing }, [
      recent,
    ]);

    expect(merged.suggestions.map((suggestion) => suggestion.text)).toEqual([
      "PLUMBING",
      ...many.slice(0, 7).map((suggestion) => suggestion.text),
    ]);
    expect(merged.didYouMean).toBe(plumbing);
  });
});

describe("GET /v1/search/suggestions (API-20.2)", () => {
  it("asks with the trimmed text and language, without a token for a guest", async () => {
    fetchMock.mockResolvedValueOnce(json(200, answer));

    const found = await fetchSuggestions("  nalli rep ", "kn", new AbortController().signal);

    expect(found).toEqual(answer);
    expect(requestAt(0).url).toBe(`${API}/v1/search/suggestions?q=nalli+rep&lang=kn`);
    expect(requestAt(0).init.headers).toEqual({});
  });

  it("sends a signed-in user's token, so the answer has their recent searches", async () => {
    auth.session = signedIn;
    auth.token = "access-1";
    const withRecent = {
      suggestions: [{ ...plumbing, kind: "RECENT", id: "h-1" }],
      didYouMean: null,
    };
    fetchMock.mockResolvedValueOnce(json(200, withRecent));

    expect(await fetchSuggestions("plu", "en", new AbortController().signal)).toEqual(withRecent);
    expect(requestAt(0).init.headers).toEqual({ Authorization: "Bearer access-1" });
  });

  it("asks as a guest when the session can't give a token", async () => {
    auth.session = signedIn;
    fetchMock.mockResolvedValueOnce(json(200, answer));

    await fetchSuggestions("plu", "en", new AbortController().signal);

    expect(requestAt(0).init.headers).toEqual({});
  });

  it("passes on the place the words name (SRCH-03.1), or an older answer without one", async () => {
    const whitefield = { text: "Whitefield", kind: "LOCALITY", id: "l-1", locale: "en" };
    const named = { ...answer, place: whitefield };
    fetchMock
      .mockResolvedValueOnce(json(200, named))
      .mockResolvedValueOnce(json(200, { ...answer, place: null }))
      .mockResolvedValueOnce(json(200, answer));
    const ask = () => fetchSuggestions("plumber in whitefield", "en", new AbortController().signal);

    expect(await ask()).toEqual(named);
    expect((await ask()).place).toBeNull();
    expect(await ask()).toEqual(answer);
  });

  it("passes a Did you mean through", async () => {
    const typo = { suggestions: [], didYouMean: { ...plumbing, locale: "en" } };
    fetchMock.mockResolvedValueOnce(json(200, typo));

    expect(await fetchSuggestions("plumbng", "en", new AbortController().signal)).toEqual(typo);
  });

  it.each([
    ["a refusal", () => json(400, { code: "validation_failed" })],
    ["a server error", () => json(503, {})],
    ["not JSON", () => new Response("<html>", { status: 200 })],
  ])("answers no suggestions, silently, for %s", async (_case, response) => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    fetchMock.mockResolvedValueOnce(response());

    expect(await fetchSuggestions("plu", "en", new AbortController().signal)).toBe(NO_SUGGESTIONS);
    expect(warn).not.toHaveBeenCalled();
    warn.mockRestore();
  });

  it.each([
    ["null", () => json(200, null)],
    ["no list", () => json(200, { didYouMean: null })],
    ["no didYouMean", () => json(200, { suggestions: [] })],
    ["a bad didYouMean", () => json(200, { suggestions: [], didYouMean: "plumbing" })],
    ["a null item", () => json(200, { suggestions: [null], didYouMean: null })],
    ["an empty text", () => json(200, { ...answer, suggestions: [{ ...plumbing, text: "" }] })],
    [
      "a text that isn't one",
      () => json(200, { suggestions: [{ ...plumbing, text: 7 }], didYouMean: null }),
    ],
    [
      "an unknown kind",
      () => json(200, { suggestions: [{ ...plumbing, kind: "OFFER" }], didYouMean: null }),
    ],
    ["a numeric id", () => json(200, { suggestions: [{ ...plumbing, id: 7 }], didYouMean: null })],
    [
      "no locale",
      () => json(200, { suggestions: [{ ...plumbing, locale: null }], didYouMean: null }),
    ],
    [
      "an unknown locale",
      () => json(200, { suggestions: [{ ...plumbing, locale: "hi" }], didYouMean: null }),
    ],
    ["a place that is only a name", () => json(200, { ...answer, place: "Whitefield" })],
  ])(
    "answers no suggestions for %s, and warns that it can't read it (CS-17)",
    async (_case, response) => {
      const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
      fetchMock.mockResolvedValueOnce(response());

      expect(await fetchSuggestions("plu", "en", new AbortController().signal)).toBe(
        NO_SUGGESTIONS,
      );
      // Without the answer, which can hold the user's recent searches.
      expect(warn).toHaveBeenCalledWith("Search suggestions answer could not be read");
      warn.mockRestore();
    },
  );

  it("answers no suggestions when the API can't be reached", async () => {
    fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));

    expect(await fetchSuggestions("plu", "en", new AbortController().signal)).toBe(NO_SUGGESTIONS);
  });

  it("answers no suggestions when the API stalls past 5 seconds", async () => {
    fetchMock.mockImplementationOnce(
      (_url, init) =>
        new Promise((_resolve, reject) =>
          init!.signal!.addEventListener("abort", () => reject(init!.signal!.reason)),
        ),
    );

    const found = fetchSuggestions("plu", "en", new AbortController().signal);
    limit.controller.abort(new DOMException("Timed out", "TimeoutError"));

    expect(await found).toBe(NO_SUGGESTIONS);
    expect(limit.ms).toBe(5_000);
  });

  it("rejects when a newer keystroke aborts it", async () => {
    const controller = new AbortController();
    fetchMock.mockImplementationOnce(() => {
      controller.abort();
      return Promise.reject(new DOMException("Aborted", "AbortError"));
    });

    await expect(fetchSuggestions("plu", "en", controller.signal)).rejects.toThrow("Aborted");
  });
});
