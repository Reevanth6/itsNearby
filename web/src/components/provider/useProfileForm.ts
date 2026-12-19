"use client";

import { useEffect, useRef, useState } from "react";
import { updateBusiness, type BusinessChanges, type ProviderRefusal } from "@/lib/provider-api";
import { changesOf, keptEdits, valuesOf, withdrawal, type ProfileValues } from "./profile-form";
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
  isSaved: boolean;
  save: () => void;
  withdrawRename: () => void;
  reloadLatest: () => void;
};

export function useProfileForm(): ProfileForm {
  const { business, replace, reload } = useBusiness();
  const [start, setStart] = useState(() => valuesOf(business));
  const [values, setValues] = useState(start);
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<ProviderRefusal | null>(null);
  const [isSaved, setIsSaved] = useState(false);
  // An answer for a form that has gone (another business, a sign-out) is dropped (§18 F7).
  const isMounted = useRef(true);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);

  const send = (changes: BusinessChanges) => {
    setIsSending(true);
    setRefusal(null);
    setIsSaved(false);
    void updateBusiness(business, changes).then((outcome) => {
      if (!isMounted.current) return;
      setIsSending(false);
      if (outcome.status !== "found") {
        setRefusal(outcome);
        return;
      }
      // A sent field takes the stored value; an edit that wasn't sent (a withdrawal sends only the
      // names) stays as typed. The fields are locked while a save is out.
      const saved = valuesOf(outcome.value);
      setStart(saved);
      setValues((typed) => keptEdits(typed, saved, changes));
      setIsSaved(true);
      replace(outcome.value);
    });
  };

  const changes = changesOf(start, values);
  return {
    values,
    change: (field, value) => {
      setIsSaved(false);
      setValues((current) => ({ ...current, [field]: value }));
    },
    hasChanges: Object.keys(changes).length > 0,
    isSending,
    refusal,
    isSaved,
    save: () => send(changes),
    withdrawRename: () => send(withdrawal(business)),
    reloadLatest: reload,
  };
}
