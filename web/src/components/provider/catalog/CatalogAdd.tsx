"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { newOfferPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { useOfferNotice, type NoticeScope, type SavedNotice } from "./offer-notice";
import { Titled } from "./Titled";

// The list's way to the offer editor and back (ST-053 slice e2; design §41.10 "The list", "The
// notice and the way back"; E2-UX6, E2-UX7, E2-UX14; S-91 to S-93): "Add" for those who may
// create, and once after a save, "Saved {title}", draft or published, with "Add another in
// {category}". The category goes through the shell's store, never the URL.

const SAVED_KEYS: Record<SavedNotice["outcome"], ProviderCopyKey> = {
  draft: "wp.offer.saved.draft",
  draftCreator: "wp.offer.saved.draftCreator",
  published: "wp.offer.saved.published",
};
const CATEGORY_PLACE = "{title}";

export function AddLink({ scope, isFirst }: { scope: NoticeScope; isFirst: boolean }) {
  const { locale } = useProviderLocale();
  return (
    <p className="catalog-add">
      <Link href={newOfferPath(scope.businessId, scope.branchId)}>
        {tp(locale, isFirst ? "wp.catalog.addFirst" : "wp.catalog.add")}
      </Link>
    </p>
  );
}

/** The editor's notice for this branch, read once when the list opens. */
export function SavedLine({ scope }: { scope: NoticeScope }) {
  const { locale } = useProviderLocale();
  const router = useRouter();
  const notices = useOfferNotice();
  const [saved, setSaved] = useState<SavedNotice | null>(null);
  useEffect(() => {
    const notice = notices.takeSaved(scope);
    if (notice !== null) setSaved(notice);
    // Once, when the list opens: reading clears it, and nothing later is this list's.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  const addAnother = tp(locale, "wp.offer.addAnother", { category: CATEGORY_PLACE });
  // The status region is there, empty, before the notice fills it, so it is announced
  // (E2-UX-B2); "Add another" stays outside it.
  return (
    <div className="offer-saved">
      <p role="status">
        {saved !== null && (
          <Titled text={tp(locale, SAVED_KEYS[saved.outcome])} name={saved.title} />
        )}
      </p>
      {saved !== null && (
        <button
          type="button"
          onClick={() => {
            notices.putStart(scope, saved.category.id);
            router.push(newOfferPath(scope.businessId, scope.branchId));
          }}
        >
          <Titled text={addAnother} name={{ text: saved.category.name, lang: undefined }} />
        </button>
      )}
    </div>
  );
}
