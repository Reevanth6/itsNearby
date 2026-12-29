import { apiBaseUrl } from "@/lib/api";
import { accessToken, getSession } from "@/lib/auth";
import { apiFetch } from "@/lib/faults/steps";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { isLocale, type Locale } from "@/lib/i18n";
import { singleSpaced, type RecentSearch } from "@/lib/recent-searches";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

// API-20.2 suggestions as the user types (SRCH-01.2, SRCH-02.1, DEC-020): categories, brands,
// localities and, when signed in, the user's recent searches; "Did you mean" when nothing
// completes.

export const suggestionKinds = ["RECENT", "CATEGORY", "BRAND", "LOCALITY"] as const;
export type SuggestionKind = (typeof suggestionKinds)[number];

/** `locale` is kn when the text has Kannada script, so it is shown in a Kannada font. */
export type Suggestion = { text: string; kind: SuggestionKind; id: string | null; locale: Locale };

export type Suggestions = {
  suggestions: Suggestion[];
  didYouMean: Suggestion | null;
  /**
   * SRCH-03.1: the place a search of the typed words starts from; null when they name none. Absent
   * from an answer a cache kept from before the API said it.
   */
  place?: Suggestion | null;
};

export const NO_SUGGESTIONS: Suggestions = { suggestions: [], didYouMean: null };

/**
 * API-20.1/20.2 refuse a text longer than this (in UTF-16 code units, as the input's maxLength
 * counts), so the input stops there rather than send a search the API refuses.
 */
export const MAX_SEARCH_QUERY_LENGTH = 200;

/** How long typing must pause before the input asks (UX `SearchBar` rule, as LocalitySearch). */
export const SUGGESTION_DELAY_MS = 250;

/** SRCH-01.2: at most 8 suggestions, at most 3 of them recent searches (as the API's defaults). */
export const MAX_SUGGESTIONS = 8;
export const MAX_RECENT_SUGGESTIONS = 3;

/** A stalled answer must not leave the input waiting: past this it shows no suggestions. */
const SUGGESTION_TIMEOUT_MS = 5_000;

/** SRCH-01.2: 2 characters, or 1 Kannada grapheme cluster, before the API suggests anything. */
const MIN_CHARACTERS = 2;
const KANNADA = /[ಀ-೿]/u;
const graphemes = new Intl.Segmenter(undefined, { granularity: "grapheme" });

/** Whether the text is long enough to ask for suggestions (the API answers nothing shorter). */
export function isLongEnough(text: string): boolean {
  const trimmed = text.trim();
  if (trimmed === "") return false;
  if (KANNADA.test(trimmed)) return true;
  return [...graphemes.segment(trimmed)].length >= MIN_CHARACTERS;
}

/**
 * kn when the text has Kannada script, so it shows in a Kannada font (as the API marks
 * suggestions).
 */
export function localeOfText(text: string): Locale {
  return KANNADA.test(text) ? "kn" : "en";
}

/**
 * A guest's recent searches on this device that start with the typed text, or have a later word
 * that does, as the API matches an account's (ENG-02, DEC-020): newest first, at most 3.
 */
export function matchingRecentSearches(
  typed: string,
  recents: readonly RecentSearch[],
): Suggestion[] {
  const wanted = comparable(typed);
  return recents
    .filter((recent) => {
      const text = comparable(recent.text);
      return text.startsWith(wanted) || text.includes(` ${wanted}`);
    })
    .slice(0, MAX_RECENT_SUGGESTIONS)
    .map((recent) => recentSuggestion(recent.text));
}

/** A recent search as a suggestion: device recents have no server id. */
export function recentSuggestion(text: string): Suggestion {
  return { text, kind: "RECENT", id: null, locale: localeOfText(text) };
}

/** The recents first, then the API's suggestions: once per text whatever its case, at most 8. */
export function withRecentSearches(
  answer: Suggestions,
  recents: readonly Suggestion[],
): Suggestions {
  const seen = new Set<string>();
  const suggestions = [...recents, ...answer.suggestions]
    .filter((suggestion) => {
      const text = comparable(suggestion.text);
      if (seen.has(text)) return false;
      seen.add(text);
      return true;
    })
    .slice(0, MAX_SUGGESTIONS);
  return { suggestions, didYouMean: answer.didYouMean };
}

/** Close to the API's normalisation (NFKC, lower case, single spaces), to match on the device. */
function comparable(text: string): string {
  return singleSpaced(text.normalize("NFKC")).toLocaleLowerCase();
}

/**
 * GET /v1/search/suggestions. A signed-in user's request carries their token, so the answer has
 * their recent searches. Any failure answers no suggestions: SCR-MC-04 hides them silently and
 * search still works. An answer of another shape is also warned about (CS-17). A request the
 * caller aborted (a newer keystroke) rejects with its AbortError.
 */
export async function fetchSuggestions(
  text: string,
  lang: Locale,
  signal: AbortSignal,
): Promise<Suggestions> {
  const headers: Record<string, string> = {};
  try {
    if (getSession().status === "signed-in") {
      const token = await accessToken();
      if (token !== null) headers.Authorization = `Bearer ${token}`;
    }
    const query = new URLSearchParams({ q: text.trim(), lang });
    const response = await apiFetch(`${apiBaseUrl()}/v1/search/suggestions?${query}`, {
      headers,
      signal: firstSignal([signal, timeoutSignal(SUGGESTION_TIMEOUT_MS)]),
    });
    if (!response.ok) return NO_SUGGESTIONS;
    const answer: unknown = await response.json();
    if (isSuggestions(answer)) return answer;
    // So a changed API shows up. Not the answer itself: it can hold the user's recent searches.
    console.warn("Search suggestions answer could not be read");
    reportUnreadable("suggestions");
    return NO_SUGGESTIONS;
  } catch (error) {
    if (signal.aborted) throw error;
    return NO_SUGGESTIONS;
  }
}

function isSuggestions(value: unknown): value is Suggestions {
  const answer = value as Partial<Record<keyof Suggestions, unknown>> | null;
  return (
    typeof answer === "object" &&
    answer !== null &&
    Array.isArray(answer.suggestions) &&
    answer.suggestions.every(isSuggestion) &&
    (answer.didYouMean === null || isSuggestion(answer.didYouMean)) &&
    (answer.place === undefined || answer.place === null || isSuggestion(answer.place))
  );
}

function isSuggestion(value: unknown): value is Suggestion {
  const suggestion = value as Partial<Record<keyof Suggestion, unknown>> | null;
  return (
    typeof suggestion === "object" &&
    suggestion !== null &&
    typeof suggestion.text === "string" &&
    suggestion.text !== "" &&
    (suggestionKinds as readonly unknown[]).includes(suggestion.kind) &&
    (suggestion.id === null || typeof suggestion.id === "string") &&
    typeof suggestion.locale === "string" &&
    isLocale(suggestion.locale)
  );
}
