"use client";

import { useState } from "react";
import { useFieldProblems } from "@/components/use-field-problems";
import { keepListingDraft, type ListingDraft } from "@/lib/claims-api";
import { codesOf } from "@/lib/field-problems";
import { changesOf, problemList, profileProblems, type ProfileValues } from "../profile-form";
import { useClaimAction } from "./useClaimAction";

// What a claimant writes for the listing they claim (ST-119 slice 7; design §4.3, DEC-105): typed,
// and kept on the press. The page reads its claim again after a file or an action; what is typed
// stays through that, and only "Reload the latest" replaces it, which says so.

/** The draft in the profile form's values, so that both forms check and send the same way. */
function valuesOf(draft: ListingDraft): ProfileValues {
  return {
    displayName: draft.displayName,
    displayNameKn: "",
    description: draft.description ?? "",
    website: draft.website ?? "",
  };
}

const hasEdits = (typed: ProfileValues, kept: ListingDraft): boolean =>
  Object.keys(changesOf(valuesOf(kept), typed)).length > 0;

/** Whether another device kept something after `mine`; the first one kept has version 1. */
const isNewer = (read: ListingDraft, mine: ListingDraft): boolean =>
  (read.version ?? 0) > (mine.version ?? 0);

export function useListingDraft(claimId: string, read: ListingDraft) {
  const [lastRead, setLastRead] = useState(read);
  const [kept, setKept] = useState(read);
  const [values, setValues] = useState(() => valuesOf(read));
  const [isReloading, setIsReloading] = useState(false);
  const start = (from: ListingDraft) => {
    setKept(from);
    setValues(valuesOf(from));
  };
  const { form, problems, check, refuseUnseen } = useFieldProblems(values, profileProblems);
  const action = useClaimAction<ListingDraft>(start, (refusal) => {
    if (refusal.status === "invalid") refuseUnseen(codesOf(refusal.fields));
  });

  // Intentional: React's "state from the previous render" pattern, once per read of the claim.
  if (lastRead !== read) {
    setLastRead(read);
    if (isReloading || (isNewer(read, kept) && !hasEdits(values, kept))) start(read);
    setIsReloading(false);
  }

  return {
    form,
    values,
    change: (field: keyof ProfileValues, value: string) =>
      setValues((current) => ({ ...current, [field]: value })),
    isSending: action.isSending,
    refusal: action.refusal,
    problems: problemList(problems),
    /** When it was kept, while that is what the fields hold. */
    keptAt: action.isSending || hasEdits(values, kept) ? undefined : kept.keptAt,
    keep: () => {
      if (!check()) return;
      const { displayName, description, website } = values;
      const words = { displayName, description, website };
      void action.run((guard) => keepListingDraft(claimId, words, kept.version ?? null, guard));
    },
    /** The next read of the claim takes the place of what is typed. */
    takeNextRead: () => {
      setIsReloading(true);
      action.clear();
    },
  };
}
