"use client";

import { useState } from "react";
import { useFieldProblems } from "@/components/use-field-problems";
import type { CallGuard } from "@/lib/auth";
import type { BranchOutcome, BranchRefusal, ProviderBranch } from "@/lib/branches-api";
import { useProviderLocale } from "../ProviderLocale";
import { serverProblems, type Problems } from "./branch-form";
import type { BranchWrites } from "./useBranchWrites";

// One section of a branch's details (ST-053 c1, c2; design §33.3, §33.10 item 4): what was typed
// over the saved values, its problems as they stand (BUG-050), why its save did nothing, and
// whether it was saved. A reload after someone else's change replaces a section nobody is editing
// and flags one that is (architect m8), which keeps what was typed (§14).

type Options<V, A> = {
  section: string;
  /** The branch's values for this section, as last read or saved. */
  saved: V;
  /** Counts the page's reloads of the branch. */
  reloads: number;
  isSame: (first: V, second: V) => boolean;
  /** What is wrong with the values, by field, before anything is sent. */
  problemsOf: (values: V) => Problems;
  writes: BranchWrites;
  /** Takes a save's answer: the branch, or the part of it the save names (c2's areas, contacts). */
  onSaved: (answer: A) => void;
};

export function useBranchSection<V extends object, A = ProviderBranch>(options: Options<V, A>) {
  const { locale } = useProviderLocale();
  const [draft, setDraft] = useState<V | null>(null);
  const [isStale, setIsStale] = useState(false);
  const [seenReloads, setSeenReloads] = useState(options.reloads);
  const [refusal, setRefusal] = useState<BranchRefusal | null>(null);
  const [isSaved, setIsSaved] = useState(false);
  // React's "state from the previous render": a reload is seen in the render that brings it.
  if (seenReloads !== options.reloads) {
    setSeenReloads(options.reloads);
    // The reload answers a refusal's "reload"; an edit kept over it is flagged instead.
    setRefusal(null);
    if (draft !== null) setIsStale(true);
  }
  const values = draft ?? options.saved;
  const { form, problems, check, refuseUnseen } = useFieldProblems(values, options.problemsOf);

  const change = (next: V) => {
    setIsSaved(false);
    setDraft(options.isSame(next, options.saved) ? null : next);
  };

  const send = async (
    call: (guard: CallGuard) => Promise<BranchOutcome<A>>,
  ): Promise<BranchOutcome<A> | null> => {
    setIsSaved(false);
    setRefusal(null);
    const outcome = await options.writes.run(options.section, call);
    if (outcome === null) return null;
    if (outcome.status === "found") {
      options.onSaved(outcome.value);
      setDraft(null);
      setIsStale(false);
      setIsSaved(true);
    } else if (outcome.status === "invalid" && outcome.fields.length > 0) {
      refuseUnseen(serverProblems(outcome.fields, locale));
    } else {
      setRefusal(outcome);
    }
    return outcome;
  };

  const isSending = options.writes.sending === options.section;
  const hasChanges = draft !== null;
  return {
    ...{ values, problems, refusal, isSaved, isStale, isSending, hasChanges, form },
    ...{ change, check, send },
  };
}
