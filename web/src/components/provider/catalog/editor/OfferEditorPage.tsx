"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { OfferCategory } from "@/lib/offer-category";
import { PUBLISHED, type Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderBusiness } from "@/lib/provider-api";
import { branchName } from "../../attention";
import { useBusinessBranches } from "../../branch/useBusinessBranches";
import { ConfirmSheet } from "../../ConfirmSheet";
import { catalogPath } from "../../paths";
import { useProviderLocale } from "../../ProviderLocale";
import { LoadingState, usePageTitle } from "../../ProviderParts";
import { ProviderRefusalNotice } from "../../ProviderRefusalNotice";
import { businessName } from "../../ProviderShell";
import { useBusiness } from "../../useProviderBusiness";
import { catalogRightsOf, type CatalogRights } from "../catalog-access";
import { isolated, offerNameOf } from "../catalog-text";
import { useOfferNotice, type NoticeScope, type SavedOutcome } from "../offer-notice";
import { ErrorSummary } from "./ErrorSummary";
import { longDateText } from "./offer-dates";
import { inputIdOf, wordsOf } from "./offer-errors";
import { fieldLabelOf } from "./offer-labels";
import { OfferForm } from "./OfferForm";
import { SavePanel } from "./SavePanel";
import { useOfferEditor, type OfferEditor } from "./useOfferEditor";

// SCR-WP-10, adding a product or service to a branch (ST-053 slice e2; design §41.10; S-77,
// S-91 to S-94). The gate is the catalog's: API-40.6b's list and API-40.4's business, never 40.7
// or the schedule. Nothing is read from the query; the way back is the list's own path. What was
// typed lives in this page's state only, guarded by Cancel, the shell's menu and `beforeunload`.

const SERVICE_AREA_ONLY = "SERVICE_AREA_ONLY";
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
  const rights = catalogRightsOf(business);
  if (!rights.canWrite) return <CannotAdd business={business} summary={summary} rights={rights} />;
  return <EditorStart key={branchId} summary={summary} rights={rights} />;
}

type BranchesRead = ReturnType<typeof useBusinessBranches>["read"];

/**
 * The list, held while the next language's comes (E2-UX6): the shared hook starts again for
 * another language, and its loading state would unmount the form and drop what was typed.
 * Another business starts again here too. Held in state, adjusted during render, so no frame
 * shows the loading state.
 */
function useHeldBranches(businessId: string, locale: Locale) {
  const branches = useBusinessBranches(businessId, locale);
  const [held, setHeld] = useState<{ businessId: string; read: BranchesRead } | null>(null);
  if (branches.read !== null && (held?.read !== branches.read || held.businessId !== businessId))
    setHeld({ businessId, read: branches.read });
  const kept = held?.businessId === businessId ? held.read : null;
  return { read: branches.read ?? kept, reload: branches.reload };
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
  const key = !props.rights.canEdit
    ? "wp.offer.new.noRole"
    : props.business.verificationStatus !== "VERIFIED"
      ? "wp.offer.new.unverified"
      : "wp.offer.new.notManaged";
  return (
    <>
      <h1>{tp(locale, "wp.offer.new.title")}</h1>
      <p role="alert">{tp(locale, key)}</p>
      <Link href={catalogPath(props.business.id, props.summary.id)}>
        {tp(locale, "wp.catalog.back", { branch: isolated(branchName(props.summary, locale)) })}
      </Link>
    </>
  );
}

/** "Add another in {category}" left the category to start in; it is read once, then gone. */
function EditorStart(props: { summary: BranchSummary; rights: CatalogRights }) {
  const scope = useScope(props.summary.id);
  const notices = useOfferNotice();
  // Read when the page opens, so the editor mounts once and in that category; the render only
  // peeks (it stays pure), and the effect takes it, so a later page doesn't start there too.
  const [start] = useState(() => notices.peekStart(scope));
  useEffect(() => {
    notices.takeStart(scope);
    // Once, when the page opens: a later render must not take what another page put.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  return <Editor {...props} scope={scope} startCategoryId={start} />;
}

function useScope(branchId: string): NoticeScope {
  const { business } = useBusiness();
  const { session } = useProviderLocale();
  return { userId: session.user?.id ?? "", businessId: business.id, branchId };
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
  usePageTitle(
    tp(locale, "wp.offer.new.pageTitle", {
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
  const worded = wordedProblems(editor, locale);
  const words = new Map<string, string>();
  for (const problem of worded)
    if (!words.has(problem.field)) words.set(problem.field, problem.words);
  return (
    <>
      <h1 id={EDITOR_TITLE_ID} tabIndex={-1}>
        {tp(locale, "wp.offer.new.title")}
      </h1>
      <Summary editor={editor} worded={worded} isLocked={isLocked} />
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

/** `words` go under the field; `entry` names the field too, for the summary (E2-UX-B1). */
type Worded = { field: string; inputId: string | null; words: string; entry: string };

/** Each problem in words, with the input it is drawn under (S-90: by lookup, never by key). */
function wordedProblems(editor: OfferEditor, locale: Locale): Worded[] {
  const context = {
    category: editor.category,
    locale,
    lastDayText: longDateText(locale, editor.validity.lastDay),
  };
  const labels = { category: editor.category, priceType: editor.draft.priceType, locale };
  return editor.problems.map((problem) => {
    const problemWords = wordsOf(problem, context);
    const field = fieldLabelOf(problem.field, labels);
    return {
      field: problem.field,
      inputId: inputIdOf(problem.field, editor.category),
      words: problemWords,
      entry:
        field === null
          ? problemWords
          : tp(locale, "wp.offer.summary.entry", { field, problem: problemWords }),
    };
  });
}

function Summary(props: { editor: OfferEditor; worded: readonly Worded[]; isLocked: boolean }) {
  const { locale } = useProviderLocale();
  const { editor } = props;
  const items = [
    ...props.worded.map(({ inputId, entry }) => ({ inputId, words: entry })),
    ...editor.refusals.map((refusal) => ({
      inputId: refusal.field === null ? null : inputIdOf(refusal.field, editor.category),
      words: tp(locale, refusal.key),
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

/** What was typed is asked about before the tab closes, and the shell's menu asks too. */
function useUnsavedGuard(isDirty: boolean) {
  const { setUnsaved } = useOfferNotice();
  useEffect(() => {
    setUnsaved(isDirty);
    if (!isDirty) return;
    const ask = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", ask);
    return () => window.removeEventListener("beforeunload", ask);
  }, [isDirty, setUnsaved]);
  useEffect(() => () => setUnsaved(false), [setUnsaved]);
}
