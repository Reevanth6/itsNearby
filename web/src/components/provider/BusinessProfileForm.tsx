"use client";

import { useEffect, useId, useRef } from "react";
import type { FieldProblem } from "@/lib/auth";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { ProviderBusiness, ProviderRefusal } from "@/lib/provider-api";
import { ClaimDraftCard } from "./ClaimDraftCard";
import { canEdit, isProfileField, problemText } from "./profile-form";
import { fieldId, LABELS, ProfileTextField } from "./ProfileTextField";
import { useProviderLocale } from "./ProviderLocale";
import { SupportLink } from "./ProviderParts";
import { SaveRefusal } from "./SaveRefusal";
import { useIsOnline } from "./useIsOnline";
import { useProfileForm, type ProfileForm } from "./useProfileForm";
import { useBusiness } from "./useProviderBusiness";

// SCR-WP-04's details (ST-053 slice b; design §12, §17.3, §20 U5/U6, §21.4; AC-b5–AC-b7, AC-b9).
// A person without `business.profile.edit` sees them read-only (AC-b9); the API decides either way.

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
  const formElement = useRef<HTMLFormElement>(null);
  const isVerified = business.verificationStatus === "VERIFIED";
  const { problems } = form;
  return (
    <>
      <ClaimDraftCard form={form} onListingWords={() => formElement.current!.focus()} />
      <form
        ref={formElement}
        tabIndex={-1}
        aria-label={tp(locale, "wp.profile.title")}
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
        <ProfileTextField field="displayName" form={form} problems={problems} />
        <ProfileTextField field="displayNameKn" form={form} problems={problems} />
        <RenamePending business={business} form={form} isOnline={isOnline} />
        <ProfileTextField field="description" form={form} problems={problems} />
        <ProfileTextField field="website" form={form} problems={problems} />
        <WebsitePending business={business} form={form} isOnline={isOnline} />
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
    </>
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

type PendingProps = { business: ProviderBusiness; form: ProfileForm; isOnline: boolean };

/** DEC-107: a new website waits for staff; customers see the approved one, or none, until then. */
function WebsitePending({ business, form, isOnline }: PendingProps) {
  const { locale } = useProviderLocale();
  const { website, websiteReview } = business;
  if (websiteReview === undefined || website === null) return null;
  const { approved } = websiteReview;
  return (
    <div className="waiting-change">
      <p>
        {approved === null
          ? tp(locale, "wp.profile.websitePending", { website })
          : tp(locale, "wp.profile.websitePendingNew", { website, approved })}
      </p>
      <button type="button" disabled={form.isSending || !isOnline} onClick={form.withdrawWebsite}>
        {tp(locale, "wp.profile.websiteWithdraw")}
      </button>
    </div>
  );
}

/** DEC-055: the new name waits for staff; customers see the public one until then (§21.4). */
function RenamePending(props: PendingProps) {
  const { locale } = useProviderLocale();
  const { pendingName, displayName } = props.business;
  if (pendingName === undefined) return null;
  return (
    <div className="waiting-change">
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
