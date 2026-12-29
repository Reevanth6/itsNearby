import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import type { Locale } from "@/lib/i18n";
import type { Suggestion, Suggestions } from "@/lib/search-suggestions";
import { SearchBox } from "./SearchBox";

// ST-033 (SCR-MC-03/04, SRCH-01.2, DEC-020): the search input suggests as the user types, lists
// the recent searches while empty, and the home shows the recent searches with Clear.

const auth = vi.hoisted(() => ({
  session: { status: "guest", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
  sendWithSession: vi.fn<(path: string, method: string) => Promise<Response>>(),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  getSession: () => auth.session,
  restoreSession: auth.restoreSession,
  getWithSession: auth.getWithSession,
  sendWithSession: auth.sendWithSession,
}));

const api = vi.hoisted(() => ({
  fetchSuggestions: vi.fn<(text: string, lang: string, signal: AbortSignal) => Promise<unknown>>(),
}));
vi.mock("@/lib/search-suggestions", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/search-suggestions")>()),
  fetchSuggestions: api.fetchSuggestions,
}));

const DELAY_MS = 250;
const RECENTS_KEY = "itsnearby.recentSearches";
const guest: Session = { status: "guest", user: null };
const signedIn: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

const suggestion = (text: string, kind: Suggestion["kind"], locale: Locale = "en"): Suggestion => ({
  text,
  kind,
  id: null,
  locale,
});
const plumbing = suggestion("Plumbing", "CATEGORY");
const philips = suggestion("Philips", "BRAND");
const nearKoramangala = suggestion("plumber Koramangala", "LOCALITY");
const answers: Record<string, Suggestions> = {
  plu: { suggestions: [nearKoramangala, plumbing, philips], didYouMean: null },
  plumbng: { suggestions: [], didYouMean: suggestion("plumber", "CATEGORY") },
};

function keepOnDevice(...texts: string[]): void {
  const items = texts.map((text, index) => ({
    text,
    searchedAt: new Date(Date.UTC(2026, 11, 8, 12 - index)).toISOString(),
  }));
  localStorage.setItem(RECENTS_KEY, JSON.stringify({ version: 1, items }));
}

function keptOnDevice(): string[] {
  const kept = localStorage.getItem(RECENTS_KEY);
  if (kept === null) return [];
  return (JSON.parse(kept) as { items: { text: string }[] }).items.map((item) => item.text);
}

type Props = Partial<Parameters<typeof SearchBox>[0]>;

/** The box as on the home; the test keeps what each submit would search for, instead of leaving. */
async function renderBox(props: Props = {}) {
  const searched: string[] = [];
  const box = (next: Props) => (
    <SearchBox locale="en" formId="site-search" action="/en/search" {...props} {...next}>
      <p>location chip</p>
    </SearchBox>
  );
  const view = render(box({}));
  const form = screen.getByRole<HTMLFormElement>("search");
  form.addEventListener("submit", (event) => {
    event.preventDefault();
    searched.push(String(new FormData(form).get("q")));
  });
  await settle();
  return {
    searched,
    form,
    rerender: async (next: Props = {}) => {
      view.rerender(box(next));
      await settle();
    },
  };
}

const input = () => screen.getByRole<HTMLInputElement>("combobox");
const optionNames = () => screen.queryAllByRole("option").map((option) => option.textContent);

async function settle(): Promise<void> {
  await act(async () => {});
}

async function typeAndPause(text: string): Promise<void> {
  fireEvent.change(input(), { target: { value: text } });
  await act(() => vi.advanceTimersByTimeAsync(DELAY_MS));
}

beforeEach(() => {
  vi.useFakeTimers();
  localStorage.clear();
  auth.session = guest;
  api.fetchSuggestions.mockImplementation((text) =>
    Promise.resolve(answers[text] ?? { suggestions: [], didYouMean: null }),
  );
});

afterEach(() => {
  vi.useRealTimers();
});

describe("the search input (SCR-MC-04)", () => {
  it("is a collapsed combobox in the search form, with the location chip after the form", async () => {
    const { form } = await renderBox();

    expect(form).toHaveAttribute("action", "/en/search");
    expect(form).toHaveAttribute("id", "site-search");
    expect(input()).toHaveAccessibleName("Search a product, service or shop");
    expect(input()).toHaveAttribute("name", "q");
    expect(input()).toHaveAttribute("aria-expanded", "false");
    expect(input()).toHaveAttribute("aria-autocomplete", "list");
    expect(input()).toHaveAttribute("autocomplete", "off");
    // API-20.1 refuses a longer text.
    expect(input()).toHaveAttribute("maxlength", "200");
    expect(document.getElementById(input().getAttribute("aria-controls")!)).not.toBeNull();
    // After the place the typed words name, which nothing typed leaves empty.
    expect(form.nextElementSibling!.textContent).toBe("");
    expect(form.nextElementSibling!.nextElementSibling).toHaveTextContent("location chip");
    expect(auth.restoreSession).toHaveBeenCalled();
  });

  it("suggests once typing pauses, grouped as Categories, Products and Places (SRCH-01.2)", async () => {
    await renderBox();

    fireEvent.change(input(), { target: { value: " plu " } });
    expect(api.fetchSuggestions).not.toHaveBeenCalled();
    await act(() => vi.advanceTimersByTimeAsync(DELAY_MS));

    expect(api.fetchSuggestions).toHaveBeenCalledWith("plu", "en", expect.any(AbortSignal));
    expect(input()).toHaveAttribute("aria-expanded", "true");
    const list = screen.getByRole("listbox", { name: "Suggestions" });
    const groups = within(list).getAllByRole("group");
    expect(groups.map((group) => within(group).getAllByRole("option")[0].textContent)).toEqual([
      "Plumbing",
      "Philips",
      "plumber Koramangala",
    ]);
    expect(groups[0]).toHaveAccessibleName("Categories");
    expect(groups[1]).toHaveAccessibleName("Products");
    expect(groups[2]).toHaveAccessibleName("Places");
    expect(screen.getByRole("option", { name: "Plumbing" })).toHaveAttribute(
      "aria-selected",
      "false",
    );
  });

  it("asks nothing for one letter, and asks for one Kannada letter, in Kannada (SRCH-02.1)", async () => {
    api.fetchSuggestions.mockResolvedValue({
      suggestions: [suggestion("ನಲ್ಲಿ ರಿಪೇರಿ", "CATEGORY", "kn")],
      didYouMean: null,
    });
    await renderBox({ locale: "kn" });

    await typeAndPause("p");
    expect(api.fetchSuggestions).not.toHaveBeenCalled();
    await typeAndPause("ನ");

    expect(api.fetchSuggestions).toHaveBeenCalledWith("ನ", "kn", expect.any(AbortSignal));
    expect(screen.getByRole("listbox")).toHaveAccessibleName("ಸಲಹೆಗಳು");
    expect(screen.getByRole("group")).toHaveAccessibleName("ವರ್ಗಗಳು");
    expect(within(screen.getByRole("option")).getByText("ನಲ್ಲಿ ರಿಪೇರಿ")).toHaveAttribute("lang", "kn");
  });

  it("offers Did you mean when nothing completes, and choosing it searches for it", async () => {
    const { searched } = await renderBox();
    await typeAndPause("plumbng");

    const didYouMean = screen.getByRole("option", { name: "Did you mean plumber?" });
    // The input keeps the focus, so its blur can't close the list before the click lands.
    expect(fireEvent.mouseDown(didYouMean)).toBe(false);
    fireEvent.click(didYouMean);

    expect(searched).toEqual(["plumber"]);
    expect(input()).toHaveValue("plumber");
    expect(input()).toHaveAttribute("aria-expanded", "false");
  });

  it("cancels the request before each keystroke and shows only the answer for the text in the box", async () => {
    await renderBox();
    await typeAndPause("plu");
    expect(optionNames()).toHaveLength(3);

    // An answer for older text is never shown.
    fireEvent.change(input(), { target: { value: "plum" } });
    expect(optionNames()).toEqual([]);
    api.fetchSuggestions.mockImplementationOnce(
      (_text, _lang, signal) =>
        new Promise((_resolve, reject) =>
          signal.addEventListener("abort", () => reject(signal.reason)),
        ),
    );
    await act(() => vi.advanceTimersByTimeAsync(DELAY_MS));
    const stalled = api.fetchSuggestions.mock.calls[1][2];
    await typeAndPause("plumb");

    expect(stalled.aborted).toBe(true);
    expect(api.fetchSuggestions.mock.calls.map(([text]) => text)).toEqual(["plu", "plum", "plumb"]);
  });

  it("moves through the options with the arrow keys, wrapping, and searches the active one on Enter", async () => {
    const { searched } = await renderBox();
    await typeAndPause("plu");
    const options = screen.getAllByRole("option");

    fireEvent.keyDown(input(), { key: "ArrowDown" });
    expect(input()).toHaveAttribute("aria-activedescendant", options[0].id);
    expect(options[0]).toHaveAttribute("aria-selected", "true");
    fireEvent.keyDown(input(), { key: "ArrowDown" });
    fireEvent.keyDown(input(), { key: "ArrowDown" });
    expect(input()).toHaveAttribute("aria-activedescendant", options[2].id);
    fireEvent.keyDown(input(), { key: "ArrowDown" });
    expect(input()).toHaveAttribute("aria-activedescendant", options[0].id);
    fireEvent.keyDown(input(), { key: "ArrowUp" });
    expect(input()).toHaveAttribute("aria-activedescendant", options[2].id);
    expect(fireEvent.keyDown(input(), { key: "Enter" })).toBe(false);

    expect(searched).toEqual(["plumber Koramangala"]);
  });

  it("closes on Escape, reopens on an arrow key, and leaves Enter alone when no option is active", async () => {
    const { searched, form } = await renderBox();
    await typeAndPause("plu");

    expect(fireEvent.keyDown(input(), { key: "Escape" })).toBe(false);
    expect(input()).toHaveAttribute("aria-expanded", "false");
    expect(input()).not.toHaveAttribute("aria-activedescendant");
    expect(fireEvent.keyDown(input(), { key: "Escape" })).toBe(true);
    fireEvent.keyDown(input(), { key: "ArrowUp" });
    expect(input()).toHaveAttribute("aria-activedescendant", screen.getAllByRole("option")[2].id);
    fireEvent.keyDown(input(), { key: "Escape" });
    expect(fireEvent.keyDown(input(), { key: "Enter" })).toBe(true);
    expect(fireEvent.keyDown(input(), { key: "a" })).toBe(true);
    fireEvent.submit(form);

    expect(searched).toEqual(["plu"]);
  });

  it("selects nothing when there is nothing to list", async () => {
    await renderBox();

    fireEvent.focus(input());
    fireEvent.keyDown(input(), { key: "ArrowDown" });

    expect(input()).toHaveAttribute("aria-expanded", "false");
    expect(input()).not.toHaveAttribute("aria-activedescendant");
  });
});

describe("recent searches in the input (ENG-02, DEC-020)", () => {
  it("lists the newest 5 while the box is empty, and closes when the input loses focus", async () => {
    keepOnDevice("plumber hsr", "tap repair", "ನಲ್ಲಿ ರಿಪೇರಿ", "philips trimmer", "pipes", "fan");
    await renderBox();

    fireEvent.focus(input());

    expect(screen.getByRole("group")).toHaveAccessibleName("Recent searches");
    expect(optionNames()).toEqual([
      "plumber hsr",
      "tap repair",
      "ನಲ್ಲಿ ರಿಪೇರಿ",
      "philips trimmer",
      "pipes",
    ]);
    expect(within(screen.getAllByRole("option")[2]).getByText("ನಲ್ಲಿ ರಿಪೇರಿ")).toHaveAttribute(
      "lang",
      "kn",
    );
    fireEvent.blur(input());
    expect(input()).toHaveAttribute("aria-expanded", "false");
  });

  it("puts a guest's matching device searches first and keeps each guest search on the device", async () => {
    keepOnDevice("plumber hsr", "PLUMBING", "fan");
    const { searched } = await renderBox();
    await typeAndPause("plu");

    expect(optionNames()).toEqual(["plumber hsr", "PLUMBING", "Philips", "plumber Koramangala"]);
    fireEvent.keyDown(input(), { key: "ArrowDown" });
    fireEvent.keyDown(input(), { key: "ArrowDown" });
    fireEvent.keyDown(input(), { key: "ArrowDown" });
    fireEvent.keyDown(input(), { key: "Enter" });

    expect(searched).toEqual(["Philips"]);
    expect(keptOnDevice()).toEqual(["Philips", "plumber hsr", "PLUMBING", "fan"]);
  });

  it("shows a signed-in user only the API's recents, and keeps nothing on the device", async () => {
    auth.session = signedIn;
    keepOnDevice("plumbing kit");
    auth.getWithSession.mockResolvedValue(
      Response.json({
        items: [{ id: "h-1", queryText: "plumber hsr", searchedAt: "2026-12-08T09:00:00Z" }],
      }),
    );
    api.fetchSuggestions.mockResolvedValue({
      suggestions: [suggestion("plumber hsr", "RECENT"), plumbing],
      didYouMean: null,
    });
    const { searched, form } = await renderBox();

    fireEvent.focus(input());
    expect(optionNames()).toEqual(["plumber hsr"]);
    await typeAndPause("plu");
    expect(optionNames()).toEqual(["plumber hsr", "Plumbing"]);
    fireEvent.submit(form);

    expect(searched).toEqual(["plu"]);
    expect(keptOnDevice()).toEqual(["plumbing kit"]);
  });

  it("reads none and keeps none until the session is known", async () => {
    auth.session = { status: "unknown", user: null };
    keepOnDevice("plumber hsr");
    const { form } = await renderBox();

    fireEvent.focus(input());
    expect(optionNames()).toEqual([]);
    fireEvent.change(input(), { target: { value: "fan" } });
    fireEvent.submit(form);

    expect(keptOnDevice()).toEqual(["plumber hsr"]);
  });

  it("shows the newer session's recents when the session changes while the older ones load", async () => {
    auth.session = signedIn;
    let answerAccount: (response: Response) => void = () => {};
    auth.getWithSession.mockReturnValue(new Promise((resolve) => (answerAccount = resolve)));
    keepOnDevice("on this device");
    const { rerender } = await renderBox();

    auth.session = guest;
    await rerender();
    answerAccount(
      Response.json({ items: [{ id: "h-1", queryText: "the account's", searchedAt: "x" }] }),
    );
    await settle();
    fireEvent.focus(input());

    expect(optionNames()).toEqual(["on this device"]);
  });
});

describe("the home's recent searches (SCR-MC-03)", () => {
  it("lists the newest 5, each searching again", async () => {
    keepOnDevice("plumber hsr", "tap repair", "ನಲ್ಲಿ ರಿಪೇರಿ", "philips trimmer", "pipes", "fan");
    const { searched } = await renderBox({ showRecentSearches: true });

    const section = screen.getByRole("region", { name: "Your recent searches" });
    const buttons = within(section)
      .getAllByRole("button")
      .filter((button) => button.className !== "remove");
    expect(buttons.map((button) => button.textContent)).toEqual([
      "plumber hsr",
      "tap repair",
      "ನಲ್ಲಿ ರಿಪೇರಿ",
      "philips trimmer",
      "pipes",
      "Clear recent searches",
    ]);
    expect(buttons[2]).toHaveAttribute("lang", "kn");
    expect(buttons[0]).toHaveAttribute("lang", "en");
    fireEvent.click(buttons[1]);

    expect(searched).toEqual(["tap repair"]);
    expect(input()).toHaveValue("tap repair");
  });

  it("clears them, and the input then lists none", async () => {
    keepOnDevice("plumber hsr", "tap repair", "fan");
    await renderBox({ showRecentSearches: true });
    fireEvent.focus(input());
    fireEvent.keyDown(input(), { key: "ArrowUp" });
    expect(input()).toHaveAttribute("aria-activedescendant");

    fireEvent.click(screen.getByRole("button", { name: "Clear recent searches" }));
    await settle();

    expect(screen.queryByRole("region")).toBeNull();
    expect(keptOnDevice()).toEqual([]);
    expect(optionNames()).toEqual([]);
    expect(input()).not.toHaveAttribute("aria-activedescendant");
  });

  it("says when the account's couldn't be cleared, and clears them on a retry", async () => {
    auth.session = signedIn;
    auth.getWithSession.mockResolvedValue(
      Response.json({
        items: [{ id: "h-1", queryText: "plumber hsr", searchedAt: "2026-12-08T09:00:00Z" }],
      }),
    );
    auth.sendWithSession
      .mockRejectedValueOnce(new Error("network"))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    await renderBox({ showRecentSearches: true });
    const clear = screen.getByRole("button", { name: "Clear recent searches" });

    fireEvent.click(clear);
    await settle();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "We couldn't clear your recent searches. Try again.",
    );
    expect(warn).toHaveBeenCalledWith("Clearing recent searches failed", expect.any(Error));
    fireEvent.click(clear);
    await settle();

    expect(auth.sendWithSession).toHaveBeenCalledWith("/v1/me/search-history", "DELETE");
    expect(screen.queryByRole("region")).toBeNull();
  });

  it("are left out of a page that doesn't ask for them (the results page)", async () => {
    keepOnDevice("plumber hsr");

    await renderBox();

    expect(screen.queryByRole("region")).toBeNull();
  });
});
