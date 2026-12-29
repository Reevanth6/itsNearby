"use client";

import { useEffect, useId, useRef } from "react";
import { FieldError } from "@/components/FieldError";
import type { FieldProblem } from "@/lib/auth";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { ProviderBusiness, ProviderRefusal } from "@/lib/provider-api";
import {
  ANNOUNCE_FROM_SHARE,
  canEdit,
  DESCRIPTION_MAXIMUM_LENGTH,
  isProfileField,
  problemText,
  type ProfileField,
} from "./profile-form";
import { useProviderLocale } from "./ProviderLocale";
import { SupportLink } from "./ProviderParts";
import { SaveRefusal } from "./SaveRefusal";
import { useIsOnline } from "./useIsOnline";
import { useProfileForm, type ProfileForm } from "./useProfileForm";
import { useBusiness } from "./useProviderBusiness";

// SCR-WP-04's details (ST-053 slice b; design §12, §17.3, §20 U5/U6, §21.4; AC-b5–AC-b7, AC-b9).
// A person without `business.profile.edit` sees them read-only (AC-b9); the API decides either way.

const LABELS: Readonly<Record<ProfileField, ProviderCopyKey>> = {
  displayName: "wp.profile.name",
  displayNameKn: "wp.profile.nameKn",
  description: "wp.profile.description",
  website: "wp.profile.website",
};

const fieldId = (field: string) => `profile-${field}`;

export function BusinessProfileForm({ categoryNames }: { categoryNames: string[] }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const categories = (
    <section aria-labelledby="profile-categories">
      <h2 id="profile-categories">{tp(locale, "wp.profile.categories")}</h2>
      <p>{categoryNames.join(", ")}</p>
      <p>{tp(locale, "wp.profile.categoriesReadOnly")}</p>
      <SupportLink />
    </section>
  );
  if (!canEdit(business)) {
    return (
      <>
        <ReadOnlyDetails business={business} locale={locale} />
        {categories}
      </>
    );
  }
  return (
    <>
      <EditableDetails business={business} />
      {categories}
    </>
  );
}

function ReadOnlyDetails({ business, locale }: { business: ProviderBusiness; locale: Locale }) {
  // An owner of a suspended or closed business holds the permission but can't edit now (canEdit);
  // the page says why (the shell, or the status section), so this line is only for a role
  // without it.
  const holdsEditPermission = business.permissions.includes("business.profile.edit");
  return (
    <>
      {!holdsEditPermission && <p>{tp(locale, "wp.profile.readOnly")}</p>}
      <dl>
        <dt>{tp(locale, "wp.profile.name")}</dt>
        <dd>{business.displayName}</dd>
        {business.displayNameKn !== null && (
          <>
            <dt>{tp(locale, "wp.profile.nameKn")}</dt>
            <dd lang="kn">{business.displayNameKn}</dd>
          </>
        )}
        {business.description !== null && (
          <>
            <dt>{tp(locale, "wp.profile.description")}</dt>
            <dd>{business.description}</dd>
          </>
        )}
        {business.website !== null && (
          <>
            <dt>{tp(locale, "wp.profile.website")}</dt>
            <dd>{business.website}</dd>
          </>
        )}
      </dl>
    </>
  );
}

function EditableDetails({ business }: { business: ProviderBusiness }) {
  const { locale } = useProviderLocale();
  const form = useProfileForm();
  const isOnline = useIsOnline();
  const isVerified = business.verificationStatus === "VERIFIED";
  const { problems } = form;
  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        form.save();
      }}
    >
      {!isVerified && <p>{tp(locale, "wp.profile.draftNew")}</p>}
      <p role="status">{isOnline ? "" : tp(locale, "wp.common.offline")}</p>
      <ErrorSummary problems={problems} refusal={form.refusal} />
      {isVerified && <p>{tp(locale, "wp.profile.renameNote")}</p>}
      <TextField field="displayName" form={form} problems={problems} />
      <TextField field="displayNameKn" form={form} problems={problems} />
      <RenamePending business={business} form={form} isOnline={isOnline} />
      <TextField
        field="description"
        form={form}
        problems={problems}
        counterMaximum={DESCRIPTION_MAXIMUM_LENGTH}
      />
      <TextField field="website" form={form} problems={problems} />
      <SaveRefusal refusal={form.refusal} onReload={form.reloadLatest} />
      <button
        type="submit"
        disabled={!form.hasChanges || form.isSending || !isOnline}
        aria-busy={form.isSending}
      >
        {tp(locale, "wp.common.save")}
      </button>
      <p role="status">{form.isSaved ? tp(locale, "wp.common.saved") : ""}</p>
    </form>
  );
}

/**
 * §20 U6: after a refused save the summary takes focus and links to each field it names. A field
 * put right leaves it (BUG-050); the focus stays where the person types.
 */
function ErrorSummary(props: {
  problems: readonly FieldProblem[];
  refusal: ProviderRefusal | null;
}) {
  const { problems, refusal } = props;
  const { locale } = useProviderLocale();
  const summary = useRef<HTMLDivElement>(null);
  const titleId = useId();
  useEffect(() => {
    if (refusal !== null) summary.current?.focus();
  }, [refusal]);
  if (problems.length === 0) return null;
  return (
    <div
      ref={summary}
      role="group"
      tabIndex={-1}
      className="error-summary"
      aria-labelledby={titleId}
    >
      <p id={titleId}>{tp(locale, "wp.error.summary", { count: problems.length })}</p>
      <ul>
        {problems.map((problem) => (
          <li key={`${problem.field}:${problem.code}`}>
            {isProfileField(problem.field) ? (
              <a href={`#${fieldId(problem.field)}`}>
                {tp(locale, LABELS[problem.field])}: {problemText(problem, locale)}
              </a>
            ) : (
              problemText(problem, locale)
            )}
          </li>
        ))}
      </ul>
    </div>
  );
}

type FieldProps = {
  field: ProfileField;
  form: ProfileForm;
  problems: readonly FieldProblem[];
  /** A long text: a text area with a counter of this many characters. */
  counterMaximum?: number;
};

function TextField({ field, form, problems, counterMaximum }: FieldProps) {
  const isMultiline = counterMaximum !== undefined;
  const { locale } = useProviderLocale();
  const problem = problems.find((item) => item.field === field);
  const id = fieldId(field);
  const described = [problem && `${id}-error`, isMultiline && `${id}-counter`].filter(Boolean);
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
      {isMultiline ? (
        <textarea {...shared} onChange={(event) => form.change(field, event.target.value)} />
      ) : (
        <input
          {...shared}
          type={field === "website" ? "url" : "text"}
          onChange={(event) => form.change(field, event.target.value)}
        />
      )}
      {isMultiline && (
        <Counter id={`${id}-counter`} max={counterMaximum} count={shared.value.length} />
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

/** DEC-055: the new name waits for staff; customers see the public one until then (§21.4). */
function RenamePending(props: {
  business: ProviderBusiness;
  form: ProfileForm;
  isOnline: boolean;
}) {
  const { locale } = useProviderLocale();
  const { pendingName, displayName } = props.business;
  if (pendingName === undefined) return null;
  return (
    <div>
      <p>
        {tp(locale, "wp.profile.renamePending", {
          name: pendingName.displayName,
          current: displayName,
        })}
      </p>
      <button
        type="button"
        disabled={props.form.isSending || !props.isOnline}
        onClick={props.form.withdrawRename}
      >
        {tp(locale, "wp.profile.renameWithdraw")}
      </button>
    </div>
  );
}
