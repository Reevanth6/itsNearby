import type { Locale } from "@/lib/i18n";
import { searchPageOf, type SearchPage } from "@/lib/search-answer";
import type { SearchOutcome, SearchRequest } from "@/lib/search-api";
import { planSearch, type RunnableSearch } from "@/lib/search-plan";
import { EMPTY_SEARCH, type SearchState } from "@/lib/search-url";
import { offerCard, searchAnswer } from "@/test/search";

// Shared by the tests of the results page's hook and components: searches, their pages, and an API
// stand-in whose answers arrive when the test says.

export const NOW = Date.parse("2026-12-10T12:00:00Z");

export const KORAMANGALA = { lat: 12.935, lon: 77.624 };

/** "fan" searched from Koramangala: the search most tests run. */
export const fanSearch: SearchState = { ...EMPTY_SEARCH, q: "fan", origin: KORAMANGALA };

export const lightSearch: SearchState = { ...EMPTY_SEARCH, q: "light", origin: KORAMANGALA };

type Asker = { userId?: string | null; locale?: Locale };

/** The plan of a search whose URL has an origin, for a known session: it can always run. */
export function runnablePlan(
  state: SearchState,
  { userId = null, locale = "en" }: Asker = {},
): RunnableSearch {
  const session =
    userId === null
      ? ({ status: "guest", user: null } as const)
      : ({ status: "signed-in", user: { id: userId } } as const);
  return planSearch({ locale, state, keptPoint: null, origin: null, session }) as RunnableSearch;
}

export const offerNumbered = (number: number) =>
  offerCard({ offerId: `offer-${number}`, title: `Fan ${number}` });

/** A page of offers numbered `from` to `to`, as the page reads the API's answer. */
export function pageOfFans(from: number, to: number, nextCursor: string | null = null): SearchPage {
  const cards = Array.from({ length: to - from + 1 }, (_, index) => offerNumbered(from + index));
  return searchPageOf(searchAnswer(cards, { nextCursor }))!;
}

export const answered = (page: SearchPage): SearchOutcome => ({ status: "answered", page });

export type AskedPage = {
  request: SearchRequest;
  signal: AbortSignal;
  answer: (outcome: SearchOutcome) => void;
  fail: (error: Error) => void;
};

/**
 * A stand-in for `fetchSearchPage`: each request waits in `asked` until the test answers it, and
 * rejects when its signal aborts, as the real one does.
 */
export function waitingSearchApi(asked: AskedPage[]) {
  return (request: SearchRequest, signal: AbortSignal): Promise<SearchOutcome> =>
    new Promise((resolve, reject) => {
      asked.push({ request, signal, answer: resolve, fail: reject });
      signal.addEventListener("abort", () => reject(signal.reason));
    });
}

/** Two points a history entry may keep: a saved Home's and a saved Work's. */
export const HOME = { lat: 12.912, lon: 77.638 };
export const WORK = { lat: 12.972, lon: 77.595 };

/** Goes back, and waits until the browser is there. */
export function goBack(): Promise<void> {
  return traverseHistory(-1);
}

/** Goes forward, and waits until the browser is there. */
export function goForward(): Promise<void> {
  return traverseHistory(1);
}

function traverseHistory(steps: number): Promise<void> {
  return new Promise((resolve) => {
    window.addEventListener("popstate", () => resolve(), { once: true });
    window.history.go(steps);
  });
}

/** As Next.js writes an entry after it had to ask the server for the page: its own fields only. */
export function dropState(): void {
  window.history.replaceState({ __NA: true }, "");
}

/**
 * A results entry come to by Back, with no point: `results-history.ts` keeps the entry Back came
 * to until another URL is shown, so without this a test could inherit an earlier test's.
 */
export function freshHistoryEntry(): void {
  newHistoryEntry("/en/search?q=fan");
  window.dispatchEvent(new PopStateEvent("popstate"));
}

/** The history entry as the visitor finds it: made by a new search, or come back to. */
export function newHistoryEntry(url = "/en/search?q=fan"): void {
  window.history.pushState({ __NA: true }, "", url);
}
