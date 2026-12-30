"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { tpAs } from "@/lib/business-kind";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { useBusinessWords } from "../business-words";
import { newOfferPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import {
  useOfferNotice,
  type CreatedNotice,
  type EditedNotice,
  type NoticeScope,
  type SavedNotice,
} from "./offer-notice";
import { Titled } from "./Titled";

// The list's way to the offer editor and back (ST-053 slice e2; design §41.10 "The list", "The
// notice and the way back"; E2-UX6, E2-UX7, E2-UX14; S-91 to S-93): "Add" for those who may
// create, and once after a save, "Saved {title}", draft or published, with "Add another in
// {category}". The category goes through the shell's store, never the URL.

const SAVED_KEYS: Record<CreatedNotice["outcome"], ProviderCopyKey> = {
  draft: "wp.offer.saved.draft",
  draftCreator: "wp.offer.saved.draftCreator",
  published: "wp.offer.saved.published",
};
const CATEGORY_PLACE = "{title}";

export function AddLink({ scope, isFirst }: { scope: NoticeScope; isFirst: boolean }) {
  const { locale } = useProviderLocale();
  const { kind } = useBusinessWords();
  return (
    <p className="catalog-add">
      <Link href={newOfferPath(scope.businessId, scope.branchId)}>
        {tpAs(locale, kind, isFirst ? "wp.catalog.addFirst" : "wp.catalog.add")}
      </Link>
    </p>
  );
}

/**
 * The editor's notice for this branch, read once when the list opens. Its words go for good once a
 * row is written to (`isWriting`): that write's result is the last one (BUG-058).
 */
export function SavedLine({ scope, isWriting }: { scope: NoticeScope; isWriting: boolean }) {
  const notices = useOfferNotice();
  const [saved, setSaved] = useState<SavedNotice | null>(null);
  const [isPast, setIsPast] = useState(false);
  useEffect(() => {
    if (isWriting) setIsPast(true);
  }, [isWriting]);
  useEffect(() => {
    const notice = notices.takeSaved(scope);
    if (notice !== null) setSaved(notice);
    // Once, when the list opens: reading clears it, and nothing later is this list's.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  // The status region is there, empty, before the notice fills it, so it is announced
  // (E2-UX-B2); "Add another" stays outside it.
  return (
    <div className="offer-saved">
      <p role="status">{saved !== null && !isPast && <SavedWords saved={saved} />}</p>
      {saved?.outcome !== undefined && saved.outcome !== "edited" && (
        <AddAnother scope={scope} saved={saved} />
      )}
    </div>
  );
}

function SavedWords({ saved }: { saved: SavedNotice }) {
  const { locale } = useProviderLocale();
  if (saved.outcome !== "edited")
    return <Titled text={tp(locale, SAVED_KEYS[saved.outcome])} name={saved.title} />;
  return <EditedWords saved={saved} />;
}

const EDITED_KEYS: Readonly<Record<string, ProviderCopyKey>> = {
  PUBLISHED: "wp.offer.edit.saved.PUBLISHED",
  DRAFT: "wp.offer.edit.saved.DRAFT",
  PAUSED: "wp.offer.edit.saved.PAUSED",
  EXPIRED: "wp.offer.edit.saved.EXPIRED",
};

/** E3-UX1, E3-UX15: an edit's words by the status saved, and what the visit confirmed. */
function EditedWords({ saved }: { saved: EditedNotice }) {
  const { locale } = useProviderLocale();
  const { kind } = useBusinessWords();
  const key = saved.isPublished
    ? "wp.offer.edit.saved.published"
    : Object.hasOwn(EDITED_KEYS, saved.status)
      ? (EDITED_KEYS[saved.status] as ProviderCopyKey)
      : "wp.offer.edit.saved.other";
  const parts = saved.confirmed.map((part) => tpAs(locale, kind, `wp.offer.edit.part.${part}`));
  return (
    <>
      <Titled text={tp(locale, key)} name={saved.title} />
      {parts.length > 0 &&
        ` ${tp(locale, "wp.offer.edit.saved.confirmed", {
          parts: new Intl.ListFormat(locale === "kn" ? "kn-IN" : "en-IN", {
            type: "conjunction",
          }).format(parts),
        })}`}
    </>
  );
}

function AddAnother({ scope, saved }: { scope: NoticeScope; saved: CreatedNotice }) {
  const { locale } = useProviderLocale();
  const router = useRouter();
  const notices = useOfferNotice();
  const addAnother = tp(locale, "wp.offer.addAnother", { category: CATEGORY_PLACE });
  return (
    <button
      type="button"
      onClick={() => {
        notices.putStart(scope, saved.category.id);
        router.push(newOfferPath(scope.businessId, scope.branchId));
      }}
    >
      <Titled text={addAnother} name={{ text: saved.category.name, lang: undefined }} />
    </button>
  );
}
