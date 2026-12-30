"use client";

import { usePathname } from "next/navigation";
import type { BusinessKind } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { ProviderOffer } from "@/lib/offers-api";
import { waitText } from "@/lib/wait-text";
import { checkWords } from "./catalog-text";
import { noticeIdOf, type ShownNotice } from "./useOfferActions";
import { useProviderLocale } from "../ProviderLocale";
import { SignInLink } from "../ProviderRefusalNotice";

// A catalog row's refusal (ST-053 slice e1; design §38.10; UX E-UX5; security S-75, S-78): said in
// the row in the page's words, never the API's, and focused after the write.

type NoticeProps = {
  offer: ProviderOffer;
  /** Whose words its checks have (DEC-112). */
  kind: BusinessKind;
  shown: ShownNotice | null;
  sending: string | null;
};

/** The row's refusal, focused after the write (E-UX5); "Try again" sends the same attempt. */
export function NoticeLine({ offer, kind, shown, sending }: NoticeProps) {
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  if (shown === null) return null;
  const { notice } = shown;
  const retry = (
    <button type="button" disabled={sending !== null} onClick={shown.retry}>
      {tp(locale, "wp.common.retry")}
    </button>
  );
  const body = (() => {
    switch (notice.kind) {
      case "retry":
        return (
          <>
            <p>{tp(locale, "wp.catalog.couldntSave")}</p>
            {retry}
          </>
        );
      case "wait":
        return (
          <>
            <p>
              {notice.seconds === null
                ? tp(locale, "wp.common.tryLater")
                : tp(locale, "wp.common.tryAgainIn", { time: waitText(notice.seconds, locale) })}
            </p>
            {retry}
          </>
        );
      case "changed":
        return <p>{tp(locale, "wp.catalog.changedElsewhere")}</p>;
      case "refused":
        return (
          <p>
            {tp(
              locale,
              notice.reason === "unmanaged"
                ? "wp.catalog.refused.unmanaged"
                : "wp.catalog.refused.other",
            )}
          </p>
        );
      case "blocked":
        return (
          <>
            <p>{tp(locale, "wp.catalog.blocked")}</p>
            <ul>
              {notice.codes.map((code) => (
                <li key={code}>{checkWords(locale, code, kind)}</li>
              ))}
            </ul>
          </>
        );
      case "signed-out":
        return (
          <>
            <p>{tp(locale, "wp.common.signedOut")}</p>
            <SignInLink returnTo={pathname} />
          </>
        );
    }
  })();
  return (
    <div id={noticeIdOf(offer.id)} tabIndex={-1} className="catalog-notice">
      {body}
    </div>
  );
}
