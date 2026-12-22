"use client";

import { useEffect, useReducer, useRef, useState } from "react";
import type { Locale } from "@/lib/i18n";
import {
  readOfferCategory,
  type OfferCategory,
  type OfferCategoryRead,
} from "@/lib/offer-category";
import type { Written } from "@/lib/offers-api";
import { NO_SUMMARY, refusalViewOf, type Summary } from "./editor-answers";
import { EMPTY_EDITOR, editorReducer } from "./editor-state";
import { createBodyOf } from "./offer-body";
import { checkDraft, type CheckContext, type Problem } from "./offer-checks";
import { validityWindowAt } from "./offer-dates";
import { EMPTY_DRAFT, type OfferDraft } from "./offer-draft";
import { useCreateOffer, type SaveAnswer } from "./useCreateOffer";

// The offer editor's state (ST-053 slice e2; design §41.10): the draft and its category, the
// category's read (again in another language, keeping every value), the page's checks on Save and
// then on change for the fields they refused, the API's answer, and the save itself.

type Options = {
  branchId: string;
  locale: Locale;
  /** "Add another in {category}": the category to start in. */
  startCategoryId: string | null;
  /** A create the API took, and the category it was saved in. */
  onSaved: (written: Written, category: OfferCategory) => void;
};

/** A state of its own instead of the form's summary. */
export type Special = "signed-out" | "landed" | null;

const CATEGORY_REQUIRED: Problem = { field: "newItem.categoryId", code: "required" };

export function useOfferEditor({ branchId, locale, startCategoryId, onSaved }: Options) {
  const [validity] = useState(() => validityWindowAt(new Date()));
  const [state, dispatch] = useReducer(editorReducer, EMPTY_EDITOR);
  const [categoryId, setCategoryId] = useState(startCategoryId);
  const [read, setRead] = useState<OfferCategoryRead | null>(null);
  const [readAttempt, setReadAttempt] = useState(0);
  // The fields the page's checks refused on Save (null: none refused), and the button pressed.
  const [refused, setRefused] = useState<ReadonlySet<string> | null>(null);
  const [isPublish, setIsPublish] = useState(false);
  const [summary, setSummary] = useState<Summary>(NO_SUMMARY);
  const [shownAt, setShownAt] = useState(0);
  const [special, setSpecial] = useState<Special>(null);
  const create = useCreateOffer();
  // The category the held attempt was built for. The picker is locked while it is held, but a
  // language switch reads the category again, and that read can fail: Try again still sends it.
  const sentFor = useRef<OfferCategory | null>(null);

  useEffect(() => {
    if (categoryId === null) return;
    let isCurrent = true;
    setRead(null);
    void readOfferCategory(categoryId, locale).then((answer) => {
      if (!isCurrent) return;
      setRead(answer);
      if (answer.status === "found") dispatch({ type: "category", category: answer.value });
    });
    return () => {
      isCurrent = false;
    };
  }, [categoryId, locale, readAttempt]);

  // The category the form is for: the one chosen once it has read, kept while it is read again in
  // another language; one that is gone or can't be read leaves none.
  const hasFailed = read !== null && read.status !== "found";
  const category = !hasFailed && state.category?.id === categoryId ? state.category : null;
  const contextOf = (publish: boolean): CheckContext | null =>
    category === null ? null : { category, isPublish: publish, ...validity };
  const checked = contextOf(isPublish);
  const pageProblems =
    refused === null
      ? []
      : checked === null
        ? [CATEGORY_REQUIRED]
        : checkDraft(state.draft, checked).filter((problem) => refused.has(problem.field));

  // The category a save was built for: the picker is locked until its answer, so it stays.
  const showAnswer = (answer: SaveAnswer, saved: OfferCategory) => {
    if (answer.kind === "saved") return onSaved(answer.written, saved);
    if (answer.kind !== "refused") return;
    const view = refusalViewOf(answer.refusal, answer.isRetry);
    if (view.kind !== "summary") return setSpecial(view.kind);
    setSummary(view.summary);
    setShownAt((count) => count + 1);
    if (view.isCategoryOutdated) setReadAttempt((count) => count + 1);
  };

  const save = async (publish: boolean) => {
    const context = contextOf(publish);
    const problems = context === null ? [CATEGORY_REQUIRED] : checkDraft(state.draft, context);
    setIsPublish(publish);
    setSummary(NO_SUMMARY);
    setSpecial(null);
    if (context === null || problems.length > 0) {
      setRefused(new Set(problems.map((problem) => problem.field)));
      setShownAt((count) => count + 1);
      return;
    }
    setRefused(null);
    const body = createBodyOf(state.draft, context.category, branchId, publish);
    sentFor.current = context.category;
    showAnswer(await create.save(body), context.category);
  };

  const tryAgain = async () => {
    const saved = sentFor.current;
    if (saved !== null) showAnswer(await create.tryAgain(), saved);
  };

  return {
    draft: state.draft,
    cleared: state.cleared,
    category,
    categoryRead: read,
    validity,
    problems: pageProblems.length > 0 ? pageProblems : summary.problems,
    refusals: pageProblems.length > 0 ? [] : summary.refusals,
    isPublishBlocked: pageProblems.length === 0 && summary.isPublishBlocked,
    shownAt,
    special,
    sending: create.state,
    isDirty: state.draft !== EMPTY_DRAFT || categoryId !== startCategoryId,
    update: (change: Partial<OfferDraft>) => dispatch({ type: "change", change }),
    chooseCategory: (id: string) => {
      if (id === categoryId) setReadAttempt((count) => count + 1);
      else setCategoryId(id);
    },
    readCategoryAgain: () => setReadAttempt((count) => count + 1),
    save,
    tryAgain,
    discard: create.discard,
  };
}

export type OfferEditor = ReturnType<typeof useOfferEditor>;
