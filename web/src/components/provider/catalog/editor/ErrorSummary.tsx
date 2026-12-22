"use client";

import { useEffect, useId, useRef } from "react";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";

// The problems of a save (ST-053 slice e2; design §41.10 "Saving", D-E2-4, E2-UX5, S-90): focused
// when it appears, headed by a count that never promises the next save works (field and category
// rules are two rounds), each problem a button that focuses its field by script, never a `#` link.
// A refused "Save and publish" says nothing was saved and offers "Save as draft instead".

export type SummaryItem = { inputId: string | null; words: string };

type Props = {
  locale: Locale;
  items: readonly SummaryItem[];
  /** A blocked publish (422 `invalid_state_transition` with checks): nothing was saved. */
  isPublishBlocked: boolean;
  /** Changes each time a save is refused, so the summary takes focus again. */
  shownAt: number;
  isLocked: boolean;
  /** Create's "Save as draft instead"; the edit page has none (E3-UX11). */
  onSaveDraftInstead?: () => void;
  /** The edit page's own heading: "Your changes were saved, but…" (E3-UX11). */
  heading?: string;
};

export function ErrorSummary(props: Props) {
  const { locale, items } = props;
  const id = useId();
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    box.current?.focus();
  }, [props.shownAt]);
  return (
    <div
      ref={box}
      tabIndex={-1}
      role="group"
      className="offer-summary"
      aria-labelledby={`${id}-title`}
    >
      <h2 id={`${id}-title`}>
        {props.heading ??
          (props.isPublishBlocked
            ? tp(locale, "wp.offer.summary.notSaved")
            : tp(locale, "wp.offer.summary.title", { count: items.length }))}
      </h2>
      {items.length > 0 && (
        <ul>
          {items.map(({ inputId, words }, index) => (
            <li key={index}>
              {inputId === null ? (
                words
              ) : (
                <button
                  type="button"
                  className="offer-summary-link"
                  onClick={() => focusInput(inputId)}
                >
                  {words}
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
      {props.isPublishBlocked && props.onSaveDraftInstead !== undefined && (
        <button type="button" disabled={props.isLocked} onClick={props.onSaveDraftInstead}>
          {tp(locale, "wp.offer.summary.saveDraftInstead")}
        </button>
      )}
    </div>
  );
}

export function focusInput(inputId: string) {
  focusElement(document.getElementById(inputId));
}

/** Focus moved to an element, scrolled to the centre first (jsdom has no `scrollIntoView`). */
export function focusElement(element: HTMLElement | null) {
  element?.scrollIntoView?.({ block: "center" });
  element?.focus();
}
