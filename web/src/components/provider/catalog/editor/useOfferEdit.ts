"use client";

import { useEffect, useRef, useState } from "react";
import { tpAs } from "@/lib/business-kind";
import type { ProviderCopyKey } from "@/lib/copy-provider";
import {
  readOfferCategory,
  type OfferCategory,
  type OfferCategoryRead,
} from "@/lib/offer-category";
import {
  PUBLISHED,
  SUSPENDED,
  readOffer,
  type OfferRefusal,
  type ProviderOffer,
} from "@/lib/offers-api";
import { useCallGuard } from "../../use-call-guard";
import { isolated, offerNameOf } from "../catalog-text";
import type { ConfirmPart } from "../catalog-writes";
import {
  blockedSummaryOf,
  editProblemsOf,
  editRefusalOf,
  readOnlyOf,
  shownProblemsOf,
  type PageRefusal,
} from "./edit-answers";
import { confirmedPartsOf } from "./edit-fields";
import {
  GROUPS_OF_PART,
  NONE,
  canPublishOf,
  type Cause,
  type EditOptions,
  type EditRead,
  type Model,
  type Notice,
} from "./edit-model";
import { NO_SUMMARY, type Summary } from "./editor-answers";
import { validityWindowAt } from "./offer-dates";
import { wordsFor, type OfferDraft } from "./offer-draft";
import {
  baseOf,
  changedGroupsOf,
  goneCategoryOf,
  isTouched,
  patchBodyOf,
  rebaseOf,
  withGroup,
  type EditBase,
  type EditGroup,
} from "./offer-edit";
import { FALLBACK_REFUSAL } from "./offer-errors";
import { useEditWrites } from "./useEditWrites";

export type { Cause, Model, Notice } from "./edit-model";

// The edit page's state (ST-053 slice e3a; design §43.11; D-E3, D-E3-5, D-E3-6, S-102, S-105,
// S-107): the offer and its category read, the base and the draft, the page's checks on the
// groups sent, and the writes: Save, "Save and publish" (PATCH, then publish at its version),
// "Still correct", and the re-read and rebase after a 412 or no answer. An answer is used only
// when it is the route's offer, branch and business; a step after an answer first checks that the
// page is still there (the guard aborts the call on a sign-out or another person).

export function useOfferEdit(options: EditOptions) {
  const { offerId, locale } = options;
  const [validity] = useState(() => validityWindowAt(new Date()));
  const takeGuard = useCallGuard();
  const writes = useEditWrites();
  const [read, setRead] = useState<EditRead>("reading");
  const [readAttempt, setReadAttempt] = useState(0);
  const [category, setCategory] = useState<{ id: string; attempt: number } | null>(null);
  const [categoryRead, setCategoryRead] = useState<OfferCategoryRead | null>(null);
  const [isCategoryReading, setIsCategoryReading] = useState(false);
  const [model, setModelState] = useState<Model | null>(null);
  const [notice, setNotice] = useState<Notice>(NONE);
  const [shownAt, setShownAt] = useState(0);
  const [said, setSaid] = useState({ words: "", count: 0 });
  const [refused, setRefused] = useState<PageRefusal>();
  const [stampShown, setStampShown] = useState({ part: null as ConfirmPart | null, count: 0 });
  const [savedTaken, setSavedTaken] = useState({ group: null as EditGroup | null, count: 0 });
  const latest = useRef<Model | null>(null);
  const first = useRef<ProviderOffer | null>(null);
  const pending = useRef<{ offer: ProviderOffer; cause: Cause } | null>(null);
  const confirmed = useRef<readonly ConfirmPart[]>([]);
  const isMounted = useRef(false);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);

  /** The model a handler works on: there is one whenever a handler can run (`isFrozen`). */
  const held = () => latest.current as Model;
  const setModel = (next: Model) => {
    latest.current = next;
    setModelState(next);
  };
  const show = (next: Notice) => {
    setNotice(next);
    setShownAt((count) => count + 1);
  };
  /** In the words of what the form is about (DEC-112). */
  const say = (key: ProviderCopyKey, values?: Record<string, string>) => {
    const words = tpAs(locale, wordsFor(held().base.category, held().draft), key, values);
    setSaid((now) => ({ words, count: now.count + 1 }));
  };
  /** S-102: the route's offer, of its branch and business. */
  const isRouteOffer = (offer: ProviderOffer) =>
    offer.id === offerId &&
    offer.branchId === options.branchId &&
    offer.businessId === options.businessId;
  /** S-102: anything else drops the draft and reads "not found", with no notice. */
  const lose = () => {
    latest.current = null;
    setModelState(null);
    setRead("not-found");
  };

  useEffect(() => {
    // No "is current" check: the editor is keyed by its offer (S-103), so an answer for another
    // offer reaches an editor that has gone, and Try again reads only after the read has ended.
    setRead("reading");
    void readOffer(offerId, takeGuard()).then((outcome) => {
      if (outcome.status === "found" && isRouteOffer(outcome.value)) {
        first.current = outcome.value;
        setRead("found");
        setCategory({ id: outcome.value.categoryId, attempt: 0 });
      } else if (outcome.status === "found" || outcome.status === "not-found") lose();
      else setRead(outcome.status === "signed-out" ? "signed-out" : "failed");
    });
    // The route's offer, again on "Try again"; the guard and the check read the route only.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [offerId, readAttempt]);

  useEffect(() => {
    if (category === null) return;
    let isCurrent = true;
    // The last answer stays while the next is read, so a read-only view doesn't flicker.
    setIsCategoryReading(true);
    void readOfferCategory(category.id, locale).then((answer) => {
      if (!isCurrent) return;
      setCategoryRead(answer);
      setIsCategoryReading(false);
      if (answer.status === "found") applyCategory(answer.value);
      // D-E8: a category gone is read-only, its values still drawn and its stamps confirmed.
      else if (answer.status === "gone") applyCategory(goneCategoryOf(category.id));
    });
    return () => {
      isCurrent = false;
    };
    // Read again in another language, keeping every value typed (D-E3-7).
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [category, locale]);

  /** The first base; the same category in another language; or a re-read's new category. */
  const applyCategory = (found: OfferCategory) => {
    const current = latest.current;
    const waiting = pending.current;
    pending.current = null;
    if (current === null) {
      const base = baseOf(first.current as ProviderOffer, found);
      return setModel({ base, draft: base.shown, flags: new Map() });
    }
    if (waiting !== null) return applyRebase(baseOf(waiting.offer, found), waiting.cause);
    setModel({ ...current, base: { ...current.base, category: found } });
  };

  const finish = (offer: ProviderOffer, isPublished: boolean) =>
    options.onSaved(offer, isPublished, confirmed.current);
  const showNotPublished = (summary: Summary) =>
    show({ kind: "summary", summary, isSavedNotPublished: true });

  const showConflict = (how: "conflict" | "lost", isSavedNotPublished = false) =>
    show({ kind: "conflict", how, isSavedNotPublished });

  /** D-E3, D-E3-6, E3-UX4: the newer version is the base, and the page says what that means. */
  const applyRebase = (next: EditBase, cause: Cause) => {
    const current = held();
    const rebased = rebaseOf(current.base, current.draft, next);
    const hasLanded =
      isTouched(current.base, current.draft) && changedGroupsOf(next, rebased.draft).length === 0;
    // S-111: a group that moved elsewhere is always named, so no stamp is confirmed unseen.
    const hasMoved = [...rebased.flags.values()].some((flag) => flag !== "landed");
    setModel({ base: next, draft: rebased.draft, flags: rebased.flags });
    if (next.offer.status === SUSPENDED) return show({ kind: "locked", reason: "suspended" });
    switch (cause.kind) {
      case "locked":
        return show({ kind: "locked", reason: cause.reason });
      case "publish":
        if (cause.how === "lost" && next.offer.status === PUBLISHED)
          return finish(next.offer, true);
        if (hasMoved) return showConflict(cause.how, cause.afterPatch);
        if (cause.afterPatch) return showNotPublished(NO_SUMMARY);
        if (cause.how === "lost") return say("wp.catalog.couldntSave");
        return showConflict("conflict");
      case "save":
        if (!hasLanded) return showConflict(cause.how);
        // D-E3-6: a PATCH found landed never publishes by itself.
        if (!cause.isPublish) return finish(next.offer, false);
        return hasMoved ? showConflict(cause.how, true) : showNotPublished(NO_SUMMARY);
      default:
        if (cause.how === "conflict" || rebased.flags.size > 0) showConflict("conflict");
    }
  };

  const reread = async (cause: Cause) => {
    const outcome = await writes.read(offerId);
    if (outcome === null || !isMounted.current) return;
    if (outcome.status === "signed-out") return show({ kind: "signed-out" });
    if (outcome.status === "found" ? !isRouteOffer(outcome.value) : outcome.status === "not-found")
      return lose();
    if (outcome.status !== "found") return show({ kind: "held", cause });
    const current = held();
    // A category refused at save is read again: it may have closed since (D-E8).
    if (cause.kind === "locked" && cause.reason === "category") readCategoryAgain();
    if (outcome.value.categoryId === current.base.category.id)
      return applyRebase(baseOf(outcome.value, current.base.category), cause);
    pending.current = { offer: outcome.value, cause };
    setCategory({ id: outcome.value.categoryId, attempt: 0 });
  };

  /** What a refused write means for the page (S-105: a lock found now re-reads and locks). */
  const afterRefusal = (outcome: OfferRefusal, cause: Cause & { how: string }) => {
    const refusal = editRefusalOf(outcome);
    switch (refusal.kind) {
      case "signed-out":
        return show({ kind: "signed-out" });
      case "not-found":
        return lose();
      case "summary":
        if (cause.kind === "publish" && cause.afterPatch) return showNotPublished(refusal.summary);
        return show({ kind: "summary", summary: refusal.summary, isSavedNotPublished: false });
      case "locked":
        return reread({ kind: "locked", reason: refusal.reason });
      default:
        return reread({ ...cause, how: refusal.kind } as Cause);
    }
  };

  const readCategoryAgain = () =>
    setCategory((now) => {
      const { id, attempt } = now as { id: string; attempt: number };
      return { id, attempt: attempt + 1 };
    });

  /**
   * One sending flag for every write; a held or locked page sends nothing (S-105). A category
   * lock still lets "Still correct" through (D-E8, E3-UX-B5): a closed category confirms.
   */
  const isFrozen = (isConfirm = false) =>
    latest.current === null ||
    writes.isOut() ||
    !options.canWrite ||
    latest.current.base.offer.status === SUSPENDED ||
    notice.kind === "held" ||
    (notice.kind === "locked" && !(isConfirm && notice.reason === "category")) ||
    notice.kind === "signed-out" ||
    isCategoryReading ||
    categoryRead === null ||
    categoryRead.status === "unavailable";

  const publishStep = async (offer: ProviderOffer, afterPatch: boolean) => {
    const outcome = await writes.publish(offer);
    if (outcome === null || !isMounted.current) return;
    if (outcome.status === "found")
      return isRouteOffer(outcome.value) ? finish(outcome.value, true) : lose();
    if (outcome.status !== "blocked")
      return afterRefusal(outcome, { kind: "publish", how: "conflict", afterPatch });
    const summary = blockedSummaryOf(outcome.fields);
    if (afterPatch) return showNotPublished(summary);
    show({ kind: "summary", summary, isSavedNotPublished: false });
  };

  const canPublishNow = (current: Model) =>
    canPublishOf(current, options.canPublish, validity.firstDay, confirmed.current);

  const save = async (isPublish: boolean) => {
    if (isFrozen() || readOnlyOf(held()) !== null) return;
    const current = held();
    // S-112: no handler publishes for someone who may not, or what is already published; D-E3-10:
    // nor an ended offer before its renew steps are done.
    if (isPublish && !canPublishNow(current)) return;
    setRefused(undefined);
    setNotice(NONE);
    const groups = changedGroupsOf(current.base, current.draft);
    if (groups.length === 0) {
      if (isPublish) return publishStep(current.base.offer, false);
      return say("wp.offer.edit.nothingChanged");
    }
    const problems = editProblemsOf({ ...current, isPublish, ...validity });
    if (problems.length > 0) {
      setRefused({ fields: new Set(problems.map((problem) => problem.field)), isPublish });
      return setShownAt((count) => count + 1);
    }
    // E3-UX4: the flags last until this Save.
    setModel({ ...current, flags: new Map() });
    const body = patchBodyOf(current.base, current.draft, groups);
    const outcome = await writes.save(current.base.offer, body);
    if (outcome === null || !isMounted.current) return;
    if (outcome.status !== "found")
      return afterRefusal(outcome, { kind: "save", how: "conflict", isPublish });
    const saved = outcome.value.offer;
    if (!isRouteOffer(saved)) return lose();
    const parts = confirmedPartsOf(groups, current.base.category, current.draft);
    confirmed.current = [...new Set([...confirmed.current, ...parts])];
    if (!isPublish) return finish(saved, false);
    // D-E3-6: the PATCH's answer is the base, and publish goes at its version.
    setModel({ ...current, base: baseOf(saved, current.base.category), flags: new Map() });
    return publishStep(saved, true);
  };

  /** "Still correct" (D-E3-5): its answer moves the stamps and the version only. */
  const confirm = async (part: ConfirmPart) => {
    if (isFrozen(true)) return;
    const { base, draft } = held();
    // S-113: a changed group is confirmed by its Save, never by "Still correct".
    const changed = changedGroupsOf(base, draft);
    if (GROUPS_OF_PART[part].some((group) => changed.includes(group))) return;
    const status = part === "stock" ? base.held.stockStatus : undefined;
    const outcome = await writes.confirm(part, base.offer, status);
    if (outcome === null || !isMounted.current) return;
    if (outcome.status !== "found") return afterConfirmRefusal(outcome);
    const { offer, isReplayed } = outcome.value;
    if (!isRouteOffer(offer)) return lose();
    // S-75: a replay may be older than the offer now, so the next write reads it first.
    if (isReplayed) return reread({ kind: "confirm", how: "replay" });
    const now = held();
    setModel({ ...now, base: baseOf(offer, now.base.category) });
    confirmed.current = [...new Set([...confirmed.current, part])];
    setStampShown((shown) => ({ part, count: shown.count + 1 }));
    say(`wp.catalog.done.${part}`, { title: isolated(offerNameOf(offer, locale).text) });
  };

  const afterConfirmRefusal = (outcome: OfferRefusal) => {
    const refusal = editRefusalOf(outcome);
    if (refusal.kind === "lost") return say("wp.catalog.couldntSave");
    // E3-UX-B4: why it was refused, and never "reload", which would lose what was typed.
    if (refusal.kind === "summary") {
      const key = refusal.summary.refusals[0]?.key;
      const isNamed = key !== undefined && key !== FALLBACK_REFUSAL.key;
      return say(isNamed ? key : "wp.catalog.couldntSave");
    }
    return afterRefusal(outcome, { kind: "confirm", how: "conflict" });
  };

  const shown = shownProblemsOf(
    refused,
    model,
    validity,
    notice.kind === "summary" ? notice.summary : NO_SUMMARY,
  );
  return {
    read,
    offer: model?.base.offer ?? first.current,
    model,
    categoryRead,
    notice,
    shownAt,
    said,
    stampShown,
    validity,
    problems: shown.problems,
    refusals: shown.refusals,
    isPublishBlocked: shown.isPublishBlocked,
    sending: writes.sending,
    isLocked: isFrozen() || writes.sending !== null,
    isConfirmLocked: isFrozen(true) || writes.sending !== null,
    savedTaken,
    /** What this visit has confirmed so far: a renew's step 2 (D-E3-10). */
    confirmedParts: confirmed.current,
    isDirty: model !== null && isTouched(model.base, model.draft),
    update: (change: Partial<OfferDraft>) => {
      const now = held();
      setModel({ ...now, draft: { ...now.draft, ...change } });
    },
    takeSaved: (group: EditGroup, groupName: string) => {
      const now = held();
      const flags = new Map(now.flags);
      flags.delete(group);
      const draft = withGroup(now.draft, now.base.shown, group, now.base.category);
      setModel({ ...now, draft, flags });
      setSavedTaken((taken) => ({ group, count: taken.count + 1 }));
      say("wp.offer.edit.flag.usedSaved", { group: isolated(groupName) });
    },
    save,
    confirm,
    tryAgain: () => {
      if (notice.kind !== "held") return;
      setNotice(NONE);
      void reread(notice.cause);
    },
    readAgain: () => setReadAttempt((count) => count + 1),
    readCategoryAgain,
  };
}

export type OfferEdit = ReturnType<typeof useOfferEdit>;
