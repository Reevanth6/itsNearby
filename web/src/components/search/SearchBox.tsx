"use client";

import Form from "next/form";
import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { flushSync } from "react-dom";
import { restoreSession, useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";
import {
  recentSearches,
  rememberGuestSearch,
  RECENT_SEARCHES_SHOWN,
  type RecentSearch,
} from "@/lib/recent-searches";
import {
  fetchSuggestions,
  isLongEnough,
  matchingRecentSearches,
  MAX_SEARCH_QUERY_LENGTH,
  NO_SUGGESTIONS,
  recentSuggestion,
  SUGGESTION_DELAY_MS,
  suggestionKinds,
  withRecentSearches,
  type Suggestion,
  type Suggestions,
} from "@/lib/search-suggestions";
import { QUERY_PLACE_OFF, type QueryPlace } from "@/lib/search-url";
import { RecentSearchesSection } from "./RecentSearchesSection";
import { TypedPlace } from "./TypedPlace";

/** The answer for one typed text: only the answer to what is in the box now is shown. */
type Answer = Suggestions & { text: string };

type SearchBoxProps = {
  locale: Locale;
  formId: string;
  /** The results page. Reached without a new document, so its skeleton shows at once. */
  action: string;
  /** The text of the search on the page; the box follows it, also on Back. */
  defaultValue?: string;
  /**
   * Searches on the page itself instead of going to `action` (the results page). `queryPlace` is
   * OFF when the visitor turned off the place their words name (SRCH-03.1).
   */
  onSearch?: (text: string, queryPlace: QueryPlace | null) => void;
  /**
   * "Your recent searches" as a section under the form: on the home page (SCR-MC-03), and on the
   * results page while nothing is typed (DEC-027 step 1).
   */
  showRecentSearches?: boolean;
  /**
   * Shown between the form and the recent searches: the location chip (SCR-MC-02) and, on the
   * results page, the page's heading and its hint.
   */
  children?: ReactNode;
};

/**
 * The search input (SCR-MC-04, SRCH-01.2, DEC-020): an ARIA combobox that suggests categories,
 * products, places and recent searches as the user types, "Did you mean" when nothing completes,
 * and the recent searches while the box is empty. Choosing a suggestion searches for it. A
 * guest's searches are kept on this device; a signed-in user's are kept by the API.
 */
export function SearchBox({
  locale,
  formId,
  action,
  defaultValue = "",
  onSearch,
  showRecentSearches = false,
  children,
}: SearchBoxProps) {
  const session = useSession();
  const [text, setText] = useState(defaultValue);
  const [followed, setFollowed] = useState(defaultValue);
  if (followed !== defaultValue) {
    setFollowed(defaultValue);
    setText(defaultValue);
  }
  // How often the recent searches' section has come back.
  const [recentsSection, setRecentsSection] = useState({ isShown: showRecentSearches, returns: 0 });
  if (recentsSection.isShown !== showRecentSearches) {
    const returns = recentsSection.returns + (showRecentSearches ? 1 : 0);
    setRecentsSection({ isShown: showRecentSearches, returns });
  }
  const [isOpen, setIsOpen] = useState(false);
  const [activeIndex, setActiveIndex] = useState(-1);
  const [answer, setAnswer] = useState<Answer | null>(null);
  /** On only while "Use my location instead" sends the form. */
  const [isPlaceOff, setIsPlaceOff] = useState(false);
  const [recents, setRecents] = useState<RecentSearch[]>([]);
  const formRef = useRef<HTMLFormElement>(null);
  const listId = useId();
  const typed = text.trim();
  const isSuggesting = isOpen && isLongEnough(typed);

  useEffect(() => {
    void restoreSession();
  }, []);

  // The account's recent searches once signed in, this device's for a guest. Read again when
  // their section comes back: on the results page the box outlives the searches made from it.
  // Not when the section goes, so that its going adds no request to the search starting then.
  useEffect(() => {
    if (session.status === "unknown") return;
    let isCurrent = true;
    void recentSearches().then((loaded) => {
      if (isCurrent) setRecents(loaded);
    });
    return () => {
      isCurrent = false;
    };
  }, [session.status, recentsSection.returns]);

  // Each keystroke cancels the request before it; the API is asked once typing pauses.
  useEffect(() => {
    if (!isSuggesting) return;
    const controller = new AbortController();
    const timer = setTimeout(() => {
      fetchSuggestions(typed, locale, controller.signal).then(
        (found) => setAnswer({ ...found, text: typed }),
        () => {
          // Only a newer keystroke rejects it (by aborting): that answer is no longer wanted.
        },
      );
    }, SUGGESTION_DELAY_MS);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [typed, isSuggesting, locale]);

  // The options in the order they show, so the arrow keys walk them top to bottom.
  const listed = listedSuggestions(typed, answer, recents, session.status === "guest");
  const shown = isOpen ? listed : NO_SUGGESTIONS;
  const options = optionsOf(shown);
  const active = activeIndex < options.length ? activeIndex : -1;
  const optionId = (index: number) => `${listId}-option-${index}`;
  // Shown with the list closed too: a tap on its button closes the list first.
  const typedPlace = answer?.text === typed ? (answer.place ?? null) : null;

  function close() {
    setIsOpen(false);
    setActiveIndex(-1);
  }

  function search(chosen: string) {
    flushSync(() => setText(chosen));
    close();
    formRef.current?.requestSubmit();
  }

  function searchFromMyLocation() {
    flushSync(() => setIsPlaceOff(true));
    // The submit handlers read the form's fields before this returns, so the choice is for this
    // search alone.
    formRef.current?.requestSubmit();
    setIsPlaceOff(false);
  }

  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      setIsOpen(true);
      // A closed list opens on the first (down) or last (up) option.
      const count = optionsOf(listed).length;
      setActiveIndex(nextIndex(active, count, event.key === "ArrowDown" ? 1 : -1));
    } else if (event.key === "Enter" && active >= 0) {
      event.preventDefault();
      search(options[active].text);
    } else if (event.key === "Escape" && isOpen) {
      event.preventDefault();
      close();
    }
  }

  return (
    <>
      <Form
        ref={formRef}
        id={formId}
        className={typedPlace === null ? "search" : "search with-place"}
        action={action}
        role="search"
        onSubmit={(event) => {
          close();
          // Searched: the results say which place they are for.
          setAnswer(null);
          if (session.status === "guest") rememberGuestSearch(text);
          if (onSearch === undefined) return;
          event.preventDefault();
          onSearch(text, isPlaceOff ? QUERY_PLACE_OFF : null);
        }}
      >
        <div className="combobox">
          <input
            name="q"
            value={text}
            maxLength={MAX_SEARCH_QUERY_LENGTH}
            placeholder={t(locale, "search.placeholder")}
            aria-label={t(locale, "search.placeholder")}
            role="combobox"
            aria-expanded={options.length > 0}
            aria-controls={listId}
            aria-autocomplete="list"
            aria-activedescendant={active >= 0 ? optionId(active) : undefined}
            autoComplete="off"
            onChange={(event) => {
              setText(event.target.value);
              setIsOpen(true);
              setActiveIndex(-1);
            }}
            onFocus={() => setIsOpen(true)}
            onBlur={close}
            onKeyDown={onKeyDown}
          />
          <SuggestionList
            locale={locale}
            listId={listId}
            shown={shown}
            active={active}
            optionId={optionId}
            onChoose={search}
          />
        </div>
        <button type="submit">{t(locale, "search.button")}</button>
        {isPlaceOff && <input type="hidden" name="queryPlace" value={QUERY_PLACE_OFF} />}
      </Form>
      <TypedPlace locale={locale} place={typedPlace} onUseMyLocation={searchFromMyLocation} />
      {children}
      {showRecentSearches && (
        <RecentSearchesSection
          locale={locale}
          recents={recents}
          onChoose={search}
          onRemoved={(removed) => setRecents((kept) => kept.filter((recent) => recent !== removed))}
          onCleared={() => setRecents([])}
        />
      )}
    </>
  );
}

type SuggestionListProps = {
  locale: Locale;
  listId: string;
  shown: Suggestions;
  active: number;
  optionId: (index: number) => string;
  onChoose: (text: string) => void;
};

/**
 * The open list: the "Did you mean" row first, then the suggestions, already in group order, under
 * the headings Recent searches, Categories, Products and Places. Options keep the focus in the input (mousedown), so a click
 * chooses before the input's blur closes the list.
 */
function SuggestionList({
  locale,
  listId,
  shown,
  active,
  optionId,
  onChoose,
}: SuggestionListProps) {
  const { didYouMean, suggestions } = shown;
  if (didYouMean === null && suggestions.length === 0) return <div id={listId} hidden />;
  const firstIndex = didYouMean === null ? 0 : 1;
  const [beforeText, afterText] = t(locale, "search.didYouMean").split("{text}");

  const option = (suggestion: Suggestion, index: number, content: ReactNode) => (
    <div
      key={optionId(index)}
      id={optionId(index)}
      role="option"
      aria-selected={index === active}
      className="option"
      onMouseDown={(event) => event.preventDefault()}
      onClick={() => onChoose(suggestion.text)}
    >
      {content}
    </div>
  );

  return (
    <div
      id={listId}
      role="listbox"
      aria-label={t(locale, "search.suggestions")}
      className="suggestions"
    >
      {didYouMean !== null &&
        option(
          didYouMean,
          0,
          <>
            {beforeText}
            <strong lang={didYouMean.locale}>{didYouMean.text}</strong>
            {afterText}
          </>,
        )}
      {suggestionKinds.map((kind) => {
        const inGroup = suggestions
          .map((suggestion, position) => ({ suggestion, index: firstIndex + position }))
          .filter(({ suggestion }) => suggestion.kind === kind);
        if (inGroup.length === 0) return null;
        const labelId = `${listId}-${kind}`;
        return (
          <div key={kind} role="group" aria-labelledby={labelId}>
            <div id={labelId} role="presentation" className="group muted">
              {t(locale, `search.group.${kind}`)}
            </div>
            {inGroup.map(({ suggestion, index }) =>
              option(suggestion, index, <span lang={suggestion.locale}>{suggestion.text}</span>),
            )}
          </div>
        );
      })}
    </div>
  );
}

/**
 * What the list shows when open: the recent searches while the box is empty, else the API's answer
 * for the text in the box (a guest's matching device recents first), in group order. Nothing while
 * the answer is for older text.
 */
function listedSuggestions(
  typed: string,
  answer: Answer | null,
  recents: readonly RecentSearch[],
  isGuest: boolean,
): Suggestions {
  if (typed === "") {
    const shownRecents = recents.slice(0, RECENT_SEARCHES_SHOWN);
    return {
      suggestions: shownRecents.map((recent) => recentSuggestion(recent.text)),
      didYouMean: null,
    };
  }
  if (answer?.text !== typed) return NO_SUGGESTIONS;
  const merged = withRecentSearches(answer, isGuest ? matchingRecentSearches(typed, recents) : []);
  const inGroupOrder = suggestionKinds.flatMap((kind) =>
    merged.suggestions.filter((suggestion) => suggestion.kind === kind),
  );
  return { suggestions: inGroupOrder, didYouMean: merged.didYouMean };
}

/** The options top to bottom: "Did you mean" first. */
function optionsOf({ suggestions, didYouMean }: Suggestions): Suggestion[] {
  return didYouMean === null ? suggestions : [didYouMean, ...suggestions];
}

/** The option one step down (+1) or up (-1), wrapping; the first or last when none is active. */
function nextIndex(active: number, count: number, step: 1 | -1): number {
  if (count === 0) return -1;
  if (active < 0) return step === 1 ? 0 : count - 1;
  return (active + step + count) % count;
}
