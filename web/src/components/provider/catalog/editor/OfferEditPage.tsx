"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useState } from "react";
import { tpAs } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { ProviderOffer } from "@/lib/offers-api";
import type { BranchSummary } from "@/lib/provider-api";
import { useTabTitle } from "@/lib/use-page-title";
import { useHeldBranches, useScope, useUnsavedGuard } from "./editor-page-parts";
import { EditView } from "./EditView";
import { wordsFor } from "./offer-draft";
import { useOfferEdit } from "./useOfferEdit";
import { branchName } from "../../attention";
import { useBusinessWords } from "../../business-words";
import { catalogPath } from "../../paths";
import { useProviderLocale } from "../../ProviderLocale";
import { LoadingState } from "../../ProviderParts";
import { ProviderRefusalNotice, SignInLink } from "../../ProviderRefusalNotice";
import { businessName } from "../../ProviderShell";
import { useBusiness } from "../../useProviderBusiness";
import { catalogRightsOf } from "../catalog-access";
import { isolated, offerNameOf } from "../catalog-text";
import type { ConfirmPart } from "../catalog-writes";
import { useOfferNotice, useStartFocus } from "../offer-notice";

// SCR-WP-10's edit half, `/catalog/{offerId}` (ST-053 slice e3a; design §43.11; S-77, S-81,
// S-102, S-103, S-110). The gate is the add page's: API-40.6b's list and API-40.4's business,
// never 40.7 or the schedule; nothing is read from the query. The offer is the route's, of its
// branch and business, or it isn't found. One editor per branch, offer and person, so one offer's
// typing never meets another's base.

export function OfferEditPage({ branchId, offerId }: { branchId: string; offerId: string }) {
  const { business } = useBusiness();
  const { locale, session } = useProviderLocale();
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
  const key = `${branchId}:${offerId}:${session.user?.id ?? ""}`;
  return <EditLoader key={key} summary={summary} offerId={offerId} />;
}

function EditLoader({ summary, offerId }: { summary: BranchSummary; offerId: string }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const router = useRouter();
  const pathname = usePathname();
  const notices = useOfferNotice();
  const scope = useScope(summary.id);
  const startFocus = useStartFocus(scope, offerId);
  const rights = catalogRightsOf(business, summary.status);
  const listPath = catalogPath(business.id, summary.id);
  const [now] = useState(() => Date.now());
  const onSaved = (
    offer: ProviderOffer,
    isPublished: boolean,
    confirmed: readonly ConfirmPart[],
  ) => {
    notices.putSaved({
      scope,
      title: offerNameOf(offer, locale),
      outcome: "edited",
      status: offer.status,
      isPublished,
      confirmed,
    });
    notices.setUnsaved(false);
    router.push(listPath);
  };
  const edit = useOfferEdit({
    offerId,
    branchId: summary.id,
    businessId: business.id,
    locale,
    canWrite: rights.canWrite,
    canPublish: rights.canPublish,
    onSaved,
  });
  // DEC-112: the category's words; the business's until it is read, and where it is gone.
  const businessKind = useBusinessWords().kind;
  const words =
    edit.model === null || edit.categoryRead?.status === "gone"
      ? businessKind
      : wordsFor(edit.model.base.category, edit.model.draft);
  const branch = isolated(branchName(summary, locale));
  // S-110: the page title names no offer, no SKU: it goes to the browser's history.
  useTabTitle(
    tpAs(locale, words, "wp.offer.edit.pageTitle", {
      branch,
      business: isolated(businessName(business, locale)),
    }),
  );
  useUnsavedGuard(edit.isDirty && rights.canWrite);
  const back = <Link href={listPath}>{tp(locale, "wp.catalog.back", { branch })}</Link>;
  if (edit.read === "reading") return <LoadingState onRetry={edit.readAgain} />;
  if (edit.read === "signed-out") return <SignInLink returnTo={pathname} />;
  if (edit.read !== "found")
    return (
      <>
        <p role="alert">
          {tpAs(
            locale,
            words,
            edit.read === "not-found" ? "wp.offer.edit.notFound" : "wp.offer.edit.readFailed",
          )}
        </p>
        {edit.read === "failed" && (
          <p>
            <button type="button" onClick={edit.readAgain}>
              {tp(locale, "wp.common.retry")}
            </button>
          </p>
        )}
        <p>{back}</p>
      </>
    );
  if (edit.model === null)
    return edit.categoryRead?.status === "unavailable" ? (
      <div role="alert">
        <p>{tp(locale, "wp.offer.category.readFailed")}</p>
        <button type="button" onClick={edit.readCategoryAgain}>
          {tp(locale, "wp.common.retry")}
        </button>
      </div>
    ) : (
      <LoadingState onRetry={edit.readCategoryAgain} />
    );
  return (
    <EditView
      edit={edit}
      model={edit.model}
      words={words}
      rights={rights}
      summary={summary}
      now={now}
      back={back}
      listPath={listPath}
      startFocus={startFocus}
    />
  );
}
