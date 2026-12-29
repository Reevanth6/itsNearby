"use client";

import { useRef } from "react";
import type { ListingDraft } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import type { ProfileField } from "../profile-form";
import { ProfileTextField } from "../ProfileTextField";
import { useProviderLocale } from "../ProviderLocale";
import { useIsOnline } from "../useIsOnline";
import { dateTimeText } from "./claim-text";
import { ClaimsRefusalLine } from "./ClaimsRefusalLine";
import { useListingDraft } from "./useListingDraft";

const FIELDS: readonly ProfileField[] = ["displayName", "description", "website"];

type Props = { claimId: string; draft: ListingDraft; onReload: () => void };

/**
 * PROV-02.1 (ST-119 slice 7, DEC-105): while our team checks the claim, its claimant prepares what
 * the listing should say. Nothing is published here, so the button isn't the page's main one; the
 * owner finds the words in the business profile's form after the approval.
 */
export function ListingDraftForm({ claimId, draft, onReload }: Props) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const form = useListingDraft(claimId, draft);
  const title = useRef<HTMLHeadingElement>(null);
  const reload = () => {
    // The refusal goes with the button that was pressed (A-UX4).
    title.current!.focus();
    form.takeNextRead();
    onReload();
  };
  return (
    <section aria-labelledby="listing-draft">
      <h2 id="listing-draft" ref={title} tabIndex={-1}>
        {tp(locale, "wp.claim.draft.title")}
      </h2>
      <p>{tp(locale, "wp.claim.draft.body")}</p>
      <form
        ref={form.form}
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          form.keep();
        }}
      >
        {FIELDS.map((field) => (
          <ProfileTextField key={field} field={field} form={form} problems={form.problems} />
        ))}
        <ClaimsRefusalLine refusal={form.refusal} formFields={FIELDS} onReload={reload} />
        <button
          type="submit"
          className="secondary"
          disabled={form.isSending || !isOnline}
          aria-busy={form.isSending}
        >
          {tp(locale, "wp.claim.draft.keep")}
        </button>
        <p role="status">
          {form.keptAt === undefined
            ? ""
            : tp(locale, "wp.claim.draft.kept", { date: dateTimeText(form.keptAt, locale) })}
        </p>
      </form>
    </section>
  );
}
