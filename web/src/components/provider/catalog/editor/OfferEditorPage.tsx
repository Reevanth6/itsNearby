"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { OfferCategory } from "@/lib/offer-category";
import { PUBLISHED, type Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderBusiness } from "@/lib/provider-api";
import { useTabTitle } from "@/lib/use-page-title";
import { branchName } from "../../attention";
import { useBusinessWords } from "../../business-words";
import { ConfirmSheet } from "../../ConfirmSheet";
import { catalogPath } from "../../paths";
import { useProviderLocale } from "../../ProviderLocale";
import { LoadingState } from "../../ProviderParts";
import { ProviderRefusalNotice } from "../../ProviderRefusalNotice";
import { businessName } from "../../ProviderShell";
import { useBusiness } from "../../useProviderBusiness";
import { catalogRightsOf, type CatalogRights } from "../catalog-access";
import { isolated, offerNameOf } from "../catalog-text";
import {
  useOfferNotice,
  useStartCategory,
  type NoticeScope,
  type SavedOutcome,
} from "../offer-notice";
import {
  SERVICE_AREA_ONLY,
  useHeldBranches,
  useScope,
  useUnsavedGuard,
  wordedProblems,
  wordsByField,
  type Worded,
} from "./editor-page-parts";
import { ErrorSummary } from "./ErrorSummary";
import { wordsFor } from "./offer-draft";
import { inputIdOf, refusalWords } from "./offer-errors";
import { OfferForm } from "./OfferForm";
import { SavePanel } from "./SavePanel";
import { useOfferEditor, type OfferEditor } from "./useOfferEditor";

// SCR-WP-10, adding a product or service to a branch (ST-053 slice e2; design §41.10; S-77,
// S-91 to S-94). The gate is the catalog's: API-40.6b's list and API-40.4's business, never 40.7
// or the schedule. Nothing is read from the query; the way back is the list's own path. What was
// typed lives in this page's state only, guarded by Cancel, the shell's menu and `beforeunload`.

export const EDITOR_TITLE_ID = "offer-editor-title";

export function OfferEditorPage({ branchId }: { branchId: string }) {
  const { business } = useBusiness();
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  const branches = useHeldBranches(business.id, locale);
  const read = branches.read;
  if (read === null) return <LoadingState onRetry={branches.reload} />;
  const summary = read.status === "found" ? read.value.find((item) => item.id === branchId) : null;
  if (read.status !== "found" || summary === undefined || summary === null)
    return (
      <ProviderRefusalNotice
        refusal={read.status === "found" ? { status: "not-found" } : read}
        returnTo={pathname}
        onRetry={branches.reload}
      />
    );
  const rights = catalogRightsOf(business, summary.status);
  if (!rights.canWrite) return <CannotAdd business={business} summary={summary} rights={rights} />;
  return <EditorStart key={branchId} summary={summary} rights={rights} />;
}

/**
 * Why this person can't add here (D-E2-1): no catalog role, or the business unverified or
 * unmanaged.
 */
function CannotAdd(props: {
  business: ProviderBusiness;
  summary: BranchSummary;
  rights: CatalogRights;
}) {
  const { locale } = useProviderLocale();
  const { kind } = useBusinessWords();
  const key = props.rights.isSuspended
    ? "wp.suspended.readOnly"
    : !props.rights.canEdit
      ? "wp.offer.new.noRole"
      : props.business.verificationStatus !== "VERIFIED"
        ? "wp.offer.new.unverified"
        : "wp.offer.new.notManaged";
  return (
    <>
      <h1>{tpAs(locale, kind, "wp.catalog.add")}</h1>
      <p role="alert">{tpAs(locale, kind, key)}</p>
      <Link href={catalogPath(props.business.id, props.summary.id)}>
        {tp(locale, "wp.catalog.back", { branch: isolated(branchName(props.summary, locale)) })}
      </Link>
    </>
  );
}

/** "Add another in {category}" left the category to start in; it is read once, then gone. */
function EditorStart(props: { summary: BranchSummary; rights: CatalogRights }) {
  const scope = useScope(props.summary.id);
  const start = useStartCategory(scope);
  return <Editor {...props} scope={scope} startCategoryId={start} />;
}

type EditorProps = {
  summary: BranchSummary;
  rights: CatalogRights;
  scope: NoticeScope;
  startCategoryId: string | null;
};

function Editor({ summary, rights, scope, startCategoryId }: EditorProps) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const router = useRouter();
  const pathname = usePathname();
  const notices = useOfferNotice();
  const listPath = catalogPath(business.id, summary.id);
  const [isLeaving, setIsLeaving] = useState(false);
  const isMounted = useRef(false);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);
  const onSaved = ({ offer }: Written, category: OfferCategory) => {
    // S-98a: an answer after the page has gone (a sign-out, a link) leaves no notice and goes
    // nowhere, whether or not the call's abort came first.
    if (!isMounted.current) return;
    // S-92: a notice only for the route's branch and business.
    if (offer.branchId === summary.id && offer.businessId === business.id)
      notices.putSaved({
        scope,
        title: offerNameOf(offer, locale),
        outcome: outcomeOf(offer.status, rights),
        category: { id: category.id, name: category.name },
      });
    notices.setUnsaved(false);
    router.push(listPath);
  };
  const editor = useOfferEditor({ branchId: summary.id, locale, startCategoryId, onSaved });
  useUnsavedGuard(editor.isDirty);
  // DEC-112: the category's words once one is chosen, the business's until then.
  const businessKind = useBusinessWords().kind;
  const formWords =
    editor.category === null ? businessKind : wordsFor(editor.category, editor.draft);
  useTabTitle(
    tpAs(locale, formWords, "wp.offer.new.pageTitle", {
      branch: isolated(branchName(summary, locale)),
      business: isolated(businessName(business, locale)),
    }),
  );
  const leave = () => {
    editor.discard();
    notices.setUnsaved(false);
    router.push(listPath);
  };
  const isLocked = editor.sending.isSending || editor.sending.held !== null;
  const worded = wordedProblems(editor.problems, {
    category: editor.category,
    priceType: editor.draft.priceType,
    words: formWords,
    lastDay: editor.validity.lastDay,
    locale,
  });
  const words = wordsByField(worded);
  return (
    <>
      <h1 id={EDITOR_TITLE_ID} tabIndex={-1}>
        {tpAs(locale, formWords, "wp.catalog.add")}
      </h1>
      <Summary
        editor={editor}
        worded={worded}
        isLocked={isLocked}
        kinds={{ form: formWords, business: businessKind }}
      />
      <OfferForm
        locale={locale}
        editor={editor}
        ownCategoryIds={business.categoryIds}
        problems={words}
        isLocked={isLocked}
        isServiceArea={summary.locationType === SERVICE_AREA_ONLY}
      />
      <SavePanel
        locale={locale}
        canPublish={rights.canPublish}
        sending={editor.sending}
        special={editor.special}
        listPath={listPath}
        returnTo={pathname}
        onSave={(isPublish) => void editor.save(isPublish)}
        onCancel={() => (editor.isDirty ? setIsLeaving(true) : leave())}
        onTryAgain={() => void editor.tryAgain()}
        onDiscard={leave}
      />
      <ConfirmSheet
        isOpen={isLeaving}
        title={tp(locale, "wp.offer.leave.title")}
        description={tp(locale, "wp.offer.leave.body")}
        keepLabel={tp(locale, "wp.offer.leave.keep")}
        confirmLabel={tp(locale, "wp.offer.leave.confirm")}
        canConfirm
        isSending={false}
        onKeep={() => setIsLeaving(false)}
        onConfirm={leave}
      />
    </>
  );
}

function outcomeOf(status: string, rights: CatalogRights): SavedOutcome {
  if (status === PUBLISHED) return "published";
  return rights.canPublish ? "draft" : "draftCreator";
}

function Summary(props: {
  editor: OfferEditor;
  worded: readonly Worded[];
  isLocked: boolean;
  kinds: { form: BusinessKind; business: BusinessKind };
}) {
  const { locale } = useProviderLocale();
  const { editor, kinds } = props;
  const items = [
    ...props.worded.map(({ inputId, entry }) => ({ inputId, words: entry })),
    ...editor.refusals.map((refusal) => ({
      inputId:
        refusal.field === null ? null : inputIdOf(refusal.field, editor.category, kinds.form),
      words: refusalWords(locale, refusal, kinds),
    })),
  ];
  if (items.length === 0) return null;
  return (
    <ErrorSummary
      locale={locale}
      items={items}
      isPublishBlocked={editor.isPublishBlocked}
      shownAt={editor.shownAt}
      isLocked={props.isLocked}
      onSaveDraftInstead={() => void editor.save(false)}
    />
  );
}
