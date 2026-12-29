"use client";

import { FieldError } from "@/components/FieldError";
import type { FieldProblem } from "@/lib/auth";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import {
  ANNOUNCE_FROM_SHARE,
  DESCRIPTION_MAXIMUM_LENGTH,
  problemText,
  type ProfileField,
  type ProfileValues,
} from "./profile-form";
import { useProviderLocale } from "./ProviderLocale";

// One text of a business's profile, with its counter and its problem (design §12 SCR-WP-04, §20
// U6): in the owner's form, and in what a claimant prepares (ST-119 slice 7), so that both ask
// for the same thing in the same words.

export const LABELS: Readonly<Record<ProfileField, ProviderCopyKey>> = {
  displayName: "wp.profile.name",
  displayNameKn: "wp.profile.nameKn",
  description: "wp.profile.description",
  website: "wp.profile.website",
};

export const fieldId = (field: string) => `profile-${field}`;

/** The part of a form's state that a field reads and changes. */
export type TextForm = {
  values: ProfileValues;
  change: (field: ProfileField, value: string) => void;
  isSending: boolean;
};

type FieldProps = { field: ProfileField; form: TextForm; problems: readonly FieldProblem[] };

/** The description is the long text: a text area with a counter. */
export function ProfileTextField({ field, form, problems }: FieldProps) {
  const { locale } = useProviderLocale();
  const isLong = field === "description";
  const problem = problems.find((item) => item.field === field);
  const id = fieldId(field);
  const described = [problem && `${id}-error`, isLong && `${id}-counter`].filter(Boolean);
  const shared = {
    id,
    value: form.values[field],
    disabled: form.isSending,
    "aria-invalid": problem !== undefined,
    "aria-describedby": described.length > 0 ? described.join(" ") : undefined,
    lang: field === "displayNameKn" ? "kn" : undefined,
  };
  return (
    <div className="field">
      <label htmlFor={id}>{tp(locale, LABELS[field])}</label>
      {isLong ? (
        <textarea
          {...shared}
          rows={4}
          onChange={(event) => form.change(field, event.target.value)}
        />
      ) : (
        <input
          {...shared}
          type={field === "website" ? "url" : "text"}
          onChange={(event) => form.change(field, event.target.value)}
        />
      )}
      {isLong && (
        <Counter
          id={`${id}-counter`}
          max={DESCRIPTION_MAXIMUM_LENGTH}
          count={shared.value.length}
        />
      )}
      {problem && <FieldError id={`${id}-error`}>{problemText(problem, locale)}</FieldError>}
    </div>
  );
}

/**
 * The visible counter is silent; a hidden polite region, always present, says it again from the
 * last 10 % of the limit, so a screen reader hears it only near the limit (§12 SCR-WP-04, UX §26
 * U16).
 */
function Counter({ id, max, count }: { id: string; max: number; count: number }) {
  const { locale } = useProviderLocale();
  const text = tp(locale, "wp.profile.counter", { count, max });
  const isNearLimit = count >= max * ANNOUNCE_FROM_SHARE;
  return (
    <>
      <p id={id} className="muted">
        {text}
      </p>
      <p className="visually-hidden" aria-live="polite">
        {isNearLimit ? text : ""}
      </p>
    </>
  );
}
