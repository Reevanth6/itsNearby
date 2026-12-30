"use client";

import { usePathname, useRouter } from "next/navigation";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { PAUSED, PUBLISHED, SUSPENDED, EXPIRED } from "@/lib/offers-api";
import type { BranchSummary } from "@/lib/provider-api";
import { useBusinessWords } from "../../business-words";
import { ConfirmSheet } from "../../ConfirmSheet";
import { useProviderLocale } from "../../ProviderLocale";
import { useBusiness } from "../../useProviderBusiness";
import {
  cardActionsOf,
  unmanagedNoticeOf,
  type CardActions,
  type CatalogRights,
} from "../catalog-access";
import { checkWords, offerNameOf } from "../catalog-text";
import { useOfferNotice, type StartFocus } from "../offer-notice";
import { Titled } from "../Titled";
import { readOnlyOf } from "./edit-answers";
import { canPublishOf } from "./edit-model";
import { EditForm } from "./EditForm";
import { SERVICE_AREA_ONLY, wordedProblems, wordsByField } from "./editor-page-parts";
import { ConflictSummary, FixedFacts, HeldNotice, firstInputOf, lockedKeyOf } from "./EditParts";
import { focusStart, RenewBox } from "./EditRenew";
import { CONFIRMS_ONLY_ID, useStampFocus, type StampContext } from "./EditStamps";
import { ErrorSummary, focusInput, type SummaryItem } from "./ErrorSummary";
import { idsOf } from "./fields";
import { isSameGroup } from "./offer-edit";
import { inputIdOf, refusalWords } from "./offer-errors";
import { ReadOnlyOffer } from "./ReadOnlyOffer";
import { SaveButton } from "./SavePanel";
import type { Model, OfferEdit } from "./useOfferEdit";
import { SignInLink } from "../../ProviderRefusalNotice";

// The edit page once the offer and its category are read (ST-053 slice e3a; design §43.11 items
// 3, 8, 9, 12 and 16; E3-UX1, E3-UX5, E3-UX10, E3-UX13, E3-UX14, E3-UX16): "Edit {title}", the kind
// and category as text, and either the form or, read-only, the values as text under a static
// reason. One status region says Saving…, a confirm's result and "Nothing has changed".

export const EDIT_TITLE_ID = "offer-edit-title";

type Props = {
  edit: OfferEdit;
  model: Model;
  /** Whose words the page speaks (DEC-112). */
  words: BusinessKind;
  rights: CatalogRights;
  summary: BranchSummary;
  now: number;
  back: ReactNode;
  listPath: string;
  /** Where the list's "Change price" or "Renew" sent the editor (S-104). */
  startFocus: StartFocus | null;
};

/** E3-UX6 c: named by the Save buttons once an identity field differs from the base. */
export const IDENTITY_CHANGED_ID = "edit-identity-changed";

export function EditView(props: Props) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const { edit, model, rights } = props;
  const { offer } = model.base;
  const reason = reasonOf(props, unmanagedNoticeOf(business));
  // D-E8: a closed category still confirms; the list and the page offer the same.
  const use = readOnlyOf(model) === "category" ? "closed" : "open";
  // E3-UX-B5: a lock for a business no longer managed confirms nothing either.
  // A closed category still confirms (D-E8); a business or offer that takes no change doesn't.
  const isRefusedNow = edit.notice.kind === "locked" && edit.notice.reason !== "category";
  const actions = isRefusedNow ? NO_CONFIRMS : cardActionsOf(offer, rights, use);
  const { words, now } = props;
  const context: StampContext = { locale, edit, model, words, actions, now };
  const pathname = usePathname();
  useStampFocus(edit.stampShown);
  useSavedFocus(edit, model);
  useEffect(() => {
    // Once, on the first draw. A read-only offer draws no price and no renew box, so it starts
    // nowhere (E3-UX7 f); the entry was taken all the same.
    if (props.startFocus !== null) focusStart(props.startFocus, model);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  const name = offerNameOf(offer, locale);
  return (
    <>
      <h1 id={EDIT_TITLE_ID} tabIndex={-1}>
        {reason === null ? (
          <Titled text={tp(locale, "wp.offer.edit.title")} name={name} />
        ) : (
          <bdi lang={name.lang}>{name.text}</bdi>
        )}
      </h1>
      <FixedFacts offer={offer} category={model.base.category} words={words} locale={locale} />
      {reason === null && <p className="offer-hint">{tp(locale, "wp.offer.edit.fixedHint")}</p>}
      {reason !== null && <Reason {...props} reason={reason} />}
      {edit.notice.kind === "signed-out" && <SignInLink returnTo={pathname} />}
      {reason === null ? <Editing {...props} context={context} /> : <ReadOnlyOffer {...context} />}
      <Said edit={edit} locale={locale} />
    </>
  );
}

const NO_CONFIRMS: CardActions = {
  confirmPrice: false,
  confirmDetails: false,
  saveStock: false,
  setAvailability: false,
  publish: "no",
  pause: false,
  remove: false,
};

/** E3-UX4 d, E3-UX-B2: "Use the saved version" takes the flag away, so focus goes to its group. */
function useSavedFocus(edit: OfferEdit, model: Model) {
  const { group } = edit.savedTaken;
  const inputId = group === null ? null : firstInputOf(group, model);
  useEffect(() => {
    if (inputId !== null) focusInput(inputId);
    // Each press moves focus once, even to the same group; nothing else moves it.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [edit.savedTaken]);
}

/** Why it can't be changed: SUSPENDED, no right to write, the category, or a lock found now. */
function reasonOf(props: Props, unmanaged: ProviderCopyKey | null): ProviderCopyKey | null {
  const locked = lockedKeyOf(props.edit.notice);
  if (locked !== null) return locked;
  if (props.model.base.offer.status === SUSPENDED) return "wp.catalog.suspended";
  if (props.rights.isSuspended) return "wp.suspended.readOnly";
  if (!props.rights.canWrite)
    return !props.rights.canEdit || unmanaged === null
      ? "wp.offer.edit.readOnly.noRights"
      : unmanaged;
  return readOnlyOf(props.model) === null ? null : "wp.offer.edit.readOnly.category";
}

/** The reasons that say it themselves. */
const SAYS_NOTHING_SAVED: ReadonlySet<ProviderCopyKey> = new Set([
  "wp.offer.edit.suspendedNow",
  "wp.suspended.now",
]);

/** E3-UX5 b, d: a static note; a lock found during an edit takes focus and says nothing saved. */
function Reason(props: Props & { reason: ProviderCopyKey }) {
  const { locale } = useProviderLocale();
  // What the category takes is said in its own words; what the person may do, in the business's.
  const businessKind = useBusinessWords().kind;
  const words = props.reason === "wp.offer.edit.readOnly.category" ? props.words : businessKind;
  const note = useRef<HTMLDivElement>(null);
  const isLockedNow = props.edit.notice.kind === "locked";
  useEffect(() => {
    if (isLockedNow) note.current?.focus();
  }, [isLockedNow]);
  return (
    <div ref={note} tabIndex={-1} className="notice">
      {isLockedNow && !SAYS_NOTHING_SAVED.has(props.reason) && (
        <p>{tp(locale, "wp.offer.edit.lockedNow")}</p>
      )}
      <p>{tpAs(locale, words, props.reason)}</p>
      <p>{props.back}</p>
    </div>
  );
}

function Editing(props: Props & { context: StampContext }) {
  const { locale } = useProviderLocale();
  const router = useRouter();
  const notices = useOfferNotice();
  const [isLeaving, setIsLeaving] = useState(false);
  const business = useBusinessWords().kind;
  const { edit, model, words } = props;
  const worded = wordedProblems(edit.problems, {
    category: model.base.category,
    priceType: model.draft.priceType,
    words,
    lastDay: edit.validity.lastDay,
    locale,
  });
  const leave = () => {
    notices.setUnsaved(false);
    router.push(props.listPath);
  };
  return (
    <>
      <EditNotices
        {...props}
        items={summaryItemsOf(props, worded, { form: words, business }, locale)}
      />
      {edit.categoryRead?.status === "unavailable" && (
        <div role="alert">
          <p>{tp(locale, "wp.offer.category.readFailed")}</p>
          <button type="button" onClick={edit.readCategoryAgain}>
            {tp(locale, "wp.common.retry")}
          </button>
        </div>
      )}
      <RenewBox locale={locale} edit={edit} model={model} canPublish={props.rights.canPublish} />
      <ClearedLine model={model} locale={locale} />
      <EditForm
        {...props.context}
        problems={wordsByField(worded)}
        isServiceArea={props.summary.locationType === SERVICE_AREA_ONLY}
      />
      <EditSave {...props} onCancel={() => (edit.isDirty ? setIsLeaving(true) : leave())} />
      <ConfirmSheet
        isOpen={isLeaving}
        title={tp(locale, "wp.offer.leave.title")}
        description={tp(locale, "wp.offer.edit.leave.body")}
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

/** A blocked publish's checks in the list's words, each at the field that fixes it (AC-e10). */
function summaryItemsOf(
  { edit, model }: Pick<Props, "edit" | "model">,
  worded: ReturnType<typeof wordedProblems>,
  kinds: { form: BusinessKind; business: BusinessKind },
  locale: Locale,
): SummaryItem[] {
  const category = model.base.category;
  const problems = edit.isPublishBlocked
    ? edit.problems.map((problem) => ({
        inputId: inputIdOf(problem.field, category, kinds.form),
        words: checkWords(locale, problem.code, kinds.form),
      }))
    : worded.map(({ inputId, entry }) => ({ inputId, words: entry }));
  return [
    ...problems,
    ...edit.refusals.map((refusal) => ({
      inputId: refusal.field === null ? null : inputIdOf(refusal.field, category, kinds.form),
      words: refusalWords(locale, refusal, kinds),
    })),
  ];
}

function EditNotices(props: Props & { items: SummaryItem[] }) {
  const { locale } = useProviderLocale();
  const { edit, model } = props;
  const { notice } = edit;
  if (notice.kind === "held")
    return <HeldNotice locale={locale} cause={notice.cause} onTryAgain={edit.tryAgain} />;
  if (notice.kind === "conflict")
    return (
      <ConflictSummary
        locale={locale}
        how={notice.how}
        flags={model.flags}
        shownAt={edit.shownAt}
        inputOf={(group) => firstInputOf(group, model)}
        isSavedNotPublished={notice.isSavedNotPublished}
        words={props.words}
      />
    );
  const isSavedNotPublished = notice.kind === "summary" && notice.isSavedNotPublished;
  if (props.items.length === 0 && !isSavedNotPublished) return null;
  return (
    <ErrorSummary
      locale={locale}
      items={props.items}
      isPublishBlocked={edit.isPublishBlocked}
      shownAt={edit.shownAt}
      isLocked={edit.isLocked}
      heading={isSavedNotPublished ? tp(locale, savedHeadingOf(props.items)) : undefined}
    />
  );
}

/** E3-UX-B3: with nothing to fix, the heading says what to do next, not a dangling colon. */
const savedHeadingOf = (items: readonly SummaryItem[]): ProviderCopyKey =>
  items.length === 0 ? "wp.offer.edit.savedNotPublishedYet" : "wp.offer.edit.savedNotPublished";

/** D-E3-1: what the category no longer takes is cleared, and saving clears it (static). */
function ClearedLine({ model, locale }: { model: Model; locale: Locale }) {
  const parts = model.base.cleared;
  if (parts.length === 0) return null;
  const fields = new Intl.ListFormat(locale === "kn" ? "kn-IN" : "en-IN", {
    type: "conjunction",
  }).format(parts.map((part) => tp(locale, `wp.offer.cleared.${part}`, { count: 0 })));
  return <p className="notice">{tp(locale, "wp.offer.edit.cleared", { fields })}</p>;
}

/** E3-UX16: one status region, drawn empty first; each message a new node, so it is read. */
function Said({ edit, locale }: { edit: OfferEdit; locale: Locale }) {
  const isSaving = edit.sending === "save" || edit.sending === "publish";
  return (
    <p role="status" className="offer-said">
      {isSaving ? (
        tp(locale, "wp.offer.saving")
      ) : (
        <span key={edit.said.count}>{edit.said.words}</span>
      )}
    </p>
  );
}

/** E3-UX1: "Save changes" for every status, with what saving means for it under the buttons. */
function EditSave(props: Props & { onCancel: () => void }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const { edit, model, rights } = props;
  const status = model.base.offer.status;
  // D-E3-10: an ended offer is offered "Save and publish" once its renew steps are done.
  const canPublishHere = canPublishOf(
    model,
    rights.canPublish,
    edit.validity.firstDay,
    edit.confirmedParts,
  );
  const { base, draft } = model;
  const isIdentityChanged = !isSameGroup("identity", draft, base.held, base.category);
  const describedBy = idsOf(CONFIRMS_ONLY_ID, isIdentityChanged ? IDENTITY_CHANGED_ID : undefined);
  const isPublic = props.summary.status === PUBLISHED && business.publicationStatus === PUBLISHED;
  return (
    <>
      <p className="offer-actions">
        <SaveButton
          isLocked={edit.isLocked}
          isPrimary={!canPublishHere}
          describedBy={describedBy}
          onClick={() => void edit.save(false)}
        >
          {tp(locale, "wp.offer.edit.save")}
        </SaveButton>{" "}
        {canPublishHere && (
          <>
            <SaveButton
              isLocked={edit.isLocked}
              isPrimary
              describedBy={describedBy}
              onClick={() => void edit.save(true)}
            >
              {tp(locale, "wp.offer.saveAndPublish")}
            </SaveButton>{" "}
          </>
        )}
        <button type="button" disabled={edit.sending !== null} onClick={props.onCancel}>
          {tp(locale, "wp.offer.cancel")}
        </button>
      </p>
      <p className="offer-hint">
        {tp(locale, hintOf(status, isPublic))}
        {!rights.canPublish && status !== PUBLISHED && (
          <> {tp(locale, "wp.catalog.publishAfterVerification")}</>
        )}
      </p>
      <p id={CONFIRMS_ONLY_ID} className="offer-hint">
        {tp(locale, "wp.offer.edit.confirmsOnlyChanged")}
      </p>
      {/* Static, not live: it is read with the buttons that name it (E3-UX6 c, E3-UX16). */}
      {isIdentityChanged && (
        <p id={IDENTITY_CHANGED_ID} className="offer-hint">
          {tpAs(locale, props.words, "wp.offer.edit.identityChanged")}
        </p>
      )}
    </>
  );
}

function hintOf(status: string, isPublic: boolean): ProviderCopyKey {
  if (status === PUBLISHED)
    return isPublic ? "wp.offer.edit.hint.PUBLISHED" : "wp.catalog.notPublic";
  if (status === PAUSED) return "wp.offer.edit.hint.PAUSED";
  return status === EXPIRED ? "wp.offer.edit.hint.EXPIRED" : "wp.offer.edit.hint.DRAFT";
}
