"use client";

import { tp } from "@/lib/copy-provider";
import { ClaimsRefusalLine } from "./claim/ClaimsRefusalLine";
import { useProviderLocale } from "./ProviderLocale";
import { useIsOnline } from "./useIsOnline";
import type { ProfileForm } from "./useProfileForm";

/**
 * SCR-WP-04, above the form that holds its words (ST-119 slice 7, DEC-105): the owner prepared
 * them while their claim was checked, and customers see them only after the Save below. Words that
 * are the listing's already have nothing to offer.
 */
export function ClaimDraftCard(props: { form: ProfileForm; onListingWords: () => void }) {
  const { form, onListingWords } = props;
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  if (!form.claimDraft.isOffered) return null;
  return (
    <section aria-labelledby="claim-draft">
      <h2 id="claim-draft">{tp(locale, "wp.profile.claimDraft.title")}</h2>
      <p>{tp(locale, "wp.profile.claimDraft.body")}</p>
      <ClaimsRefusalLine refusal={form.claimDraft.refusal} />
      <button
        type="button"
        disabled={form.isSending || !isOnline}
        aria-busy={form.claimDraft.isDeleting}
        onClick={() => {
          void form.takeListingWords().then((isDone) => {
            // The card goes with its button, so the focus moves to the form it was about.
            if (isDone) onListingWords();
          });
        }}
      >
        {tp(locale, "wp.profile.claimDraft.discard")}
      </button>
    </section>
  );
}
