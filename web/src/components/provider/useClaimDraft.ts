"use client";

import { useState } from "react";
import { deleteListingDraft, type ClaimsRefusal } from "@/lib/claims-api";
import type { ClaimDraft } from "@/lib/provider-api";
import { useClaimAction } from "./claim/useClaimAction";
import { useCallGuard } from "./use-call-guard";

// What the owner wrote while their claim was checked, in the profile's form (ST-119 slice 7;
// design §4.3, DEC-105): offered as the page opens, until a save used it or it is thrown away. The
// form goes on from what it read, so a later read of the business doesn't bring it back.

export type ClaimDraftState = {
  words: ClaimDraft | null;
  isDeleting: boolean;
  /** Why it couldn't be thrown away; it is still there. */
  refusal: ClaimsRefusal | null;
  throwAway: () => Promise<boolean>;
  used: () => void;
};

export function useClaimDraft(draft: ClaimDraft | undefined): ClaimDraftState {
  const [words, setWords] = useState(draft ?? null);
  const { isSending, refusal, run } = useClaimAction<true>(() => setWords(null));
  const guard = useCallGuard();
  return {
    words,
    isDeleting: isSending,
    refusal,
    throwAway: () => run((itsGuard) => deleteListingDraft(words!.claimId, itsGuard)),
    used: () => {
      if (words === null) return;
      setWords(null);
      // Its words are saved, so a delete that fails takes nothing from anyone: it is offered once
      // more the next time, and the retention deletes it in the end (design §4.6).
      void deleteListingDraft(words.claimId, guard());
    },
  };
}
