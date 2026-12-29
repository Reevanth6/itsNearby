"use client";

import { useEffect, useRef, useState } from "react";
import type { FieldProblem } from "@/lib/auth";
import { codesOf, problemsNow, type Refusal } from "@/lib/field-problems";
import { updateBusiness, type BusinessChanges, type ProviderRefusal } from "@/lib/provider-api";
import {
  changesOf,
  keptEdits,
  problemList,
  profileProblems,
  valuesOf,
  withDraft,
  withdrawal,
  type ProfileValues,
} from "./profile-form";
import { useClaimDraft, type ClaimDraftState } from "./useClaimDraft";
import { useBusiness } from "./useProviderBusiness";

// The business profile form's state (ST-053 slice b; design §17.3, §21.4; AC-b5–AC-b7): what is
// typed, what was saved, and why a save did nothing. A refusal keeps what was typed (M5); only
// "Reload the latest" replaces it, and says so.

export type ProfileForm = {
  values: ProfileValues;
  change: (field: keyof ProfileValues, value: string) => void;
  hasChanges: boolean;
  isSending: boolean;
  refusal: ProviderRefusal | null;
  /** The fields the API refused, until each is put right (BUG-050). */
  problems: FieldProblem[];
  isSaved: boolean;
  claimDraft: ClaimDraftState & { isOffered: boolean };
  /** Throws the draft away and puts the listing's own words back; whether that was done. */
  takeListingWords: () => Promise<boolean>;
  save: () => void;
  withdrawRename: () => void;
  /** Takes a waiting website back: customers keep the approved one, or none (ST-121). */
  withdrawWebsite: () => void;
  reloadLatest: () => void;
};

export function useProfileForm(): ProfileForm {
  const { business, replace, reload } = useBusiness();
  const [start, setStart] = useState(() => valuesOf(business));
  const claimDraft = useClaimDraft(business.claimDraft);
  const [values, setValues] = useState(() => withDraft(start, claimDraft.words));
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<ProviderRefusal | null>(null);
  const [refused, setRefused] = useState<Refusal<ProfileValues> | null>(null);
  const [isSaved, setIsSaved] = useState(false);
  // An answer for a form that has gone (another business, a sign-out) is dropped (§18 F7).
  const isMounted = useRef(true);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);

  const send = (changes: BusinessChanges, onSaved?: () => void) => {
    setIsSending(true);
    setRefusal(null);
    setRefused(null);
    setIsSaved(false);
    void updateBusiness(business, changes).then((outcome) => {
      if (!isMounted.current) return;
      setIsSending(false);
      if (outcome.status !== "found") {
        setRefusal(outcome);
        if (outcome.status === "invalid")
          setRefused({ canRecheck: false, problems: codesOf(outcome.fields), values });
        return;
      }
      // A sent field takes the stored value; an edit that wasn't sent (a withdrawal sends only the
      // names) stays as typed. The fields are locked while a save is out.
      const saved = valuesOf(outcome.value);
      setStart(saved);
      setValues((typed) => keptEdits(typed, saved, changes));
      setIsSaved(true);
      replace(outcome.value);
      onSaved?.();
    });
  };

  const changes = changesOf(start, values);
  const problems = problemsNow(refused, values, profileProblems);
  return {
    values,
    change: (field, value) => {
      setIsSaved(false);
      setValues((current) => ({ ...current, [field]: value }));
    },
    hasChanges: Object.keys(changes).length > 0,
    isSending: isSending || claimDraft.isDeleting,
    refusal,
    problems: problemList(problems),
    isSaved,
    claimDraft: {
      ...claimDraft,
      isOffered: Object.keys(changesOf(start, withDraft(start, claimDraft.words))).length > 0,
    },
    takeListingWords: async () => {
      const isGone = await claimDraft.throwAway();
      if (isGone) setValues((typed) => ({ ...start, displayNameKn: typed.displayNameKn }));
      return isGone;
    },
    save: () => send(changes, claimDraft.used),
    withdrawRename: () => send(withdrawal(business)),
    withdrawWebsite: () => send({ website: business.websiteReview?.approved ?? "" }),
    reloadLatest: reload,
  };
}
