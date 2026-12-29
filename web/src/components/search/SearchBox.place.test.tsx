import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Suggestion, Suggestions } from "@/lib/search-suggestions";
import { SearchBox } from "./SearchBox";

// ST-119 (SRCH-03.1, DEC-104): the place read from what is typed, and searching from one's own
// location instead of it.

vi.mock("@/lib/auth", () => ({
  useSession: () => ({ status: "guest", user: null }),
  getSession: () => ({ status: "guest", user: null }),
  restoreSession: () => Promise.resolve(),
}));

const api = vi.hoisted(() => ({
  fetchSuggestions: vi.fn<(text: string) => Promise<unknown>>(),
}));
vi.mock("@/lib/search-suggestions", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/search-suggestions")>()),
  fetchSuggestions: api.fetchSuggestions,
}));

const place = (text: string): Suggestion => ({ text, kind: "LOCALITY", id: "l-1", locale: "en" });
const plumbing: Suggestion = { text: "Plumbing", kind: "CATEGORY", id: "c-1", locale: "en" };
const answers: Record<string, Suggestions> = {
  "plumber in whitefield": {
    suggestions: [plumbing],
    didYouMean: null,
    place: place("Whitefield"),
  },
  "plumber in hsr": { suggestions: [], didYouMean: null, place: place("HSR Layout") },
  plumber: { suggestions: [plumbing], didYouMean: null, place: null },
};

type Props = Partial<Parameters<typeof SearchBox>[0]>;

async function renderBox(props: Props = {}) {
  const sent: Record<string, FormDataEntryValue>[] = [];
  render(<SearchBox locale="en" formId="site-search" action="/en/search" {...props} />);
  const form = screen.getByRole<HTMLFormElement>("search");
  // After React's own handler, which stops the browser when the page searches itself.
  document.body.addEventListener("submit", (event) => {
    sent.push(Object.fromEntries(new FormData(form)));
    event.preventDefault();
  });
  await act(async () => {});
  return { sent, form };
}

const input = () => screen.getByRole<HTMLInputElement>("combobox");
const instead = () => screen.queryByRole("button", { name: "Use my location instead" });

async function type(text: string): Promise<void> {
  fireEvent.change(input(), { target: { value: text } });
  await act(() => vi.advanceTimersByTimeAsync(250));
}

beforeEach(() => {
  vi.useFakeTimers();
  localStorage.clear();
  api.fetchSuggestions.mockImplementation((text) => Promise.resolve(answers[text]));
});

afterEach(() => {
  vi.useRealTimers();
});

describe("the place the typed words name", () => {
  it("is said under the box, outside the list, whose options stay suggestions only", async () => {
    const { form } = await renderBox();
    // There from the start, or a screen reader wouldn't say what comes into it.
    const line = form.nextElementSibling!.querySelector("[aria-live='polite']");
    expect(line).toBeEmptyDOMElement();

    await type("plumber in whitefield");

    expect(line).toHaveTextContent(/^In Whitefield$/);
    expect(instead()).toBeVisible();
    const list = screen.getByRole("listbox");
    expect(
      within(list)
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual(["Plumbing"]);
    expect(list).not.toContainElement(instead());
    // The open list starts below the line.
    expect(screen.getByRole("search")).toHaveClass("with-place");
  });

  it("stays while the list is closed, so its button can be reached", async () => {
    await renderBox();
    await type("plumber in whitefield");

    fireEvent.blur(input());

    expect(screen.queryByRole("listbox")).toBeNull();
    expect(instead()).toBeVisible();
  });

  it("goes when the words change, and comes back for another place", async () => {
    await renderBox();
    await type("plumber in whitefield");

    fireEvent.change(input(), { target: { value: "plumber" } });
    expect(instead()).toBeNull();
    await act(() => vi.advanceTimersByTimeAsync(250));
    expect(instead()).toBeNull();
    expect(screen.getByRole("search")).not.toHaveClass("with-place");
    await type("plumber in hsr");

    expect(screen.getByText("In HSR Layout")).toBeVisible();
  });

  it("isn't used when the visitor says so: the same words are searched at once", async () => {
    const { sent } = await renderBox();
    await type("plumber in whitefield");

    fireEvent.click(instead()!);

    expect(sent).toEqual([{ q: "plumber in whitefield", queryPlace: "OFF" }]);
    expect(instead()).toBeNull();
  });

  it("is used by the next search again", async () => {
    const { sent, form } = await renderBox();
    await type("plumber in whitefield");
    fireEvent.click(instead()!);

    await type("plumber in hsr");
    fireEvent.submit(form);

    expect(sent.at(-1)).toEqual({ q: "plumber in hsr" });
  });

  it("is turned off on the results page itself", async () => {
    const onSearch = vi.fn<(text: string, queryPlace: string | null) => void>();
    await renderBox({ onSearch });
    await type("plumber in whitefield");

    fireEvent.click(instead()!);

    expect(onSearch).toHaveBeenCalledExactlyOnceWith("plumber in whitefield", "OFF");
  });
});
