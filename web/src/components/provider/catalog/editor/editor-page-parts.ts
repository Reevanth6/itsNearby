"use client";

import { useEffect, useState } from "react";
import type { BusinessKind } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { OfferCategory } from "@/lib/offer-category";
import type { PriceType } from "@/lib/price-types";
import { useBusinessBranches } from "../../branch/useBusinessBranches";
import { useProviderLocale } from "../../ProviderLocale";
import { useBusiness } from "../../useProviderBusiness";
import { useOfferNotice, type NoticeScope } from "../offer-notice";
import type { Problem } from "./offer-checks";
import { longDateText } from "./offer-dates";
import { inputIdOf, wordsOf } from "./offer-errors";
import { fieldLabelOf } from "./offer-labels";

// What the add and the edit pages share (ST-053 slices e2 and e3a; design §41.10, §43.11): the
// branches read and held across a language switch, the notice store's scope, the unsaved guard,
// and each problem in words with the input it is drawn under.

export const SERVICE_AREA_ONLY = "SERVICE_AREA_ONLY";

type BranchesRead = ReturnType<typeof useBusinessBranches>["read"];

/**
 * The list, held while the next language's comes (E2-UX6): the shared hook starts again for
 * another language, and its loading state would unmount the form and drop what was typed.
 * Another business starts again here too. Held in state, adjusted during render, so no frame
 * shows the loading state.
 */
export function useHeldBranches(businessId: string, locale: Locale) {
  const branches = useBusinessBranches(businessId, locale);
  const [held, setHeld] = useState<{ businessId: string; read: BranchesRead } | null>(null);
  if (branches.read !== null && (held?.read !== branches.read || held.businessId !== businessId))
    setHeld({ businessId, read: branches.read });
  const kept = held?.businessId === businessId ? held.read : null;
  return { read: branches.read ?? kept, reload: branches.reload };
}

export function useScope(branchId: string): NoticeScope {
  const { business } = useBusiness();
  const { session } = useProviderLocale();
  return { userId: session.user?.id ?? "", businessId: business.id, branchId };
}

/** `words` go under the field; `entry` names the field too, for the summary (E2-UX-B1). */
export type Worded = { field: string; inputId: string | null; words: string; entry: string };

export type WordingContext = {
  category: OfferCategory | null;
  priceType: PriceType | null;
  /** Whose words the form speaks (DEC-112). */
  words: BusinessKind;
  /** The last day "valid until" takes. */
  lastDay: string;
  locale: Locale;
};

/** Each problem in words, with the input it is drawn under (S-90: by lookup, never by key). */
export function wordedProblems(problems: readonly Problem[], context: WordingContext): Worded[] {
  const { category, words, locale } = context;
  const errors = { category, words, locale, lastDayText: longDateText(locale, context.lastDay) };
  const labels = { category, priceType: context.priceType, words, locale };
  return problems.map((problem) => {
    const problemWords = wordsOf(problem, errors);
    const field = fieldLabelOf(problem.field, labels);
    return {
      field: problem.field,
      inputId: inputIdOf(problem.field, category, words),
      words: problemWords,
      entry:
        field === null
          ? problemWords
          : tp(locale, "wp.offer.summary.entry", { field, problem: problemWords }),
    };
  });
}

/** The first problem's words for each field, as the groups draw them. */
export function wordsByField(worded: readonly Worded[]): ReadonlyMap<string, string> {
  const words = new Map<string, string>();
  for (const problem of worded)
    if (!words.has(problem.field)) words.set(problem.field, problem.words);
  return words;
}

/** What was typed is asked about before the tab closes, and the shell's menu asks too. */
export function useUnsavedGuard(isDirty: boolean) {
  const { setUnsaved } = useOfferNotice();
  useEffect(() => {
    setUnsaved(isDirty);
    if (!isDirty) return;
    const ask = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", ask);
    return () => window.removeEventListener("beforeunload", ask);
  }, [isDirty, setUnsaved]);
  useEffect(() => () => setUnsaved(false), [setUnsaved]);
}
