"use client";

import Link from "next/link";
import { useState } from "react";
import { PUBLISHABLE_STATUSES } from "@/lib/branches-api";
import type { Claim } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { useBusinessBranches } from "../branch/useBusinessBranches";
import { ONBOARDING_PATH } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { SupportLink } from "../ProviderParts";
import { businessPath } from "../ProviderShell";
import {
  dateText,
  missingEvidence,
  reasonText,
  statusText,
  WITHDRAWABLE_STATUSES,
} from "./claim-text";
import { AppealForm, ReplyForm, SubmitClaim, WithdrawClaim } from "./ClaimForms";
import { EvidenceSection } from "./EvidenceSection";
import { ListingDraftForm } from "./ListingDraftForm";

// What each claim state says and lets the person do (ST-053 slice f; design §27.2, §28.3 U30,
// U35–U38; DEC-059 items 2 and 3; AC-f3, AC-f4).

type Props = {
  claim: Claim;
  /** The claim is being read again, so its files may not be the ones shown. */
  isReading: boolean;
  onActed: (next: Claim) => void;
  onReload: () => void;
};

/** U35: "Status: …" and the one thing that matters now. */
export function ClaimSummary({ claim }: { claim: Claim }) {
  const { locale } = useProviderLocale();
  return (
    <>
      <p>
        <strong>
          {tp(locale, "wp.claim.statusLine", { status: statusText(claim.status, locale) })}
        </strong>
      </p>
      <SummaryLine claim={claim} locale={locale} />
    </>
  );
}

function SummaryLine({ claim, locale }: { claim: Claim; locale: Locale }) {
  switch (claim.status) {
    case "DRAFT": {
      const missing = missingEvidence(claim);
      const items = missing.map((key) => tp(locale, key)).join(" ");
      return (
        <>
          {missing.length > 0 && <p>{tp(locale, "wp.claim.evidence.stillNeeded", { items })}</p>}
          {claim.submitBy && (
            <p>{tp(locale, "wp.claim.submitBy", { date: dateText(claim.submitBy, locale) })}</p>
          )}
        </>
      );
    }
    case "INFO_REQUESTED":
      // U50: what the team asks for (VerificationDecisions' request-info codes), then by when.
      return (
        <>
          {claim.decisionReasonCode !== null && (
            <p>{reasonText(claim.decisionReasonCode, locale)}</p>
          )}
          {claim.respondBy !== null && (
            <p>{tp(locale, "wp.claim.replyBy", { date: dateText(claim.respondBy, locale) })}</p>
          )}
        </>
      );
    case "SUBMITTED":
    case "IN_REVIEW":
    case "APPEALED":
      return <p>{tp(locale, "wp.claim.reviewTime")}</p>;
    case "REJECTED":
      return <RejectedLines claim={claim} locale={locale} />;
    case "APPROVED":
      return <p>{tp(locale, "wp.claim.approved")}</p>;
    default:
      return null;
  }
}

/** U30, DEC-059 item 2: the reason's line, then whether and until when an appeal can go. */
function RejectedLines({ claim, locale }: { claim: Claim; locale: Locale }) {
  return (
    <>
      {claim.decisionReasonCode !== null && <p>{reasonText(claim.decisionReasonCode, locale)}</p>}
      {claim.decisionReasonCode === "CONFLICT_RESOLVED" && <SupportLink />}
      {/* U59: the listing to claim instead is found from step 1. */}
      {claim.decisionReasonCode === "DUPLICATE" && (
        <Link href={ONBOARDING_PATH}>{tp(locale, "wp.claim.findListing")}</Link>
      )}
      {claim.appealBy !== null ? (
        <p>{tp(locale, "wp.claim.appealBy", { date: dateText(claim.appealBy, locale) })}</p>
      ) : (
        <AppealClosed reason={claim.appealClosedReason} locale={locale} />
      )}
    </>
  );
}

function AppealClosed({ reason, locale }: { reason: string | null; locale: Locale }) {
  switch (reason) {
    case "APPEALED":
      return <p>{tp(locale, "wp.claim.appealUsed")}</p>;
    case "WINDOW_PASSED":
      return <p>{tp(locale, "wp.claim.appealExpired")}</p>;
    case "BUSINESS_VERIFIED":
      return <p>{tp(locale, "wp.claim.appealVerified")}</p>;
    default:
      return null;
  }
}

/**
 * The team's note with a request or a decision: plain text with its line breaks, never a link
 * (S-38, U41). The API says until when each stands (BUG-045).
 */
export function TeamNote({ note }: { note: string | null }) {
  const { locale } = useProviderLocale();
  if (note === null || note.trim() === "") return null;
  return (
    <section aria-labelledby="team-note">
      <h2 id="team-note">{tp(locale, "wp.claim.teamMessage")}</h2>
      <p dir="auto" className="provider-note">
        {note}
      </p>
    </section>
  );
}

export function ClaimPanel({ claim, isReading, onActed, onReload }: Props) {
  const { locale } = useProviderLocale();
  // W-UX8: what sends the claim's files waits for each upload and removal, and for the read that
  // shows its result: sent before, it would go without the file, or name one that is gone.
  const [filesOnTheWay, setFilesOnTheWay] = useState(0);
  const isFilesBusy = filesOnTheWay > 0 || isReading;
  const files = (
    <EvidenceSection
      claim={claim}
      onReload={onReload}
      onBusy={(isBusy) => setFilesOnTheWay((count) => count + (isBusy ? 1 : -1))}
    />
  );
  const sending = { claim, isFilesBusy, onActed, onReload };
  const withdraw = WITHDRAWABLE_STATUSES.has(claim.status) ? (
    <WithdrawClaim claim={claim} onActed={onActed} onReload={onReload} />
  ) : null;
  // Its key keeps what is typed there while the claim goes from one status to the next.
  const listingDraft = claim.listingDraft && (
    <ListingDraftForm
      key="listing-draft"
      claimId={claim.id}
      draft={claim.listingDraft}
      onReload={onReload}
    />
  );
  switch (claim.status) {
    case "DRAFT":
      return (
        <>
          {files}
          <SubmitClaim {...sending} />
          {listingDraft}
          {withdraw}
        </>
      );
    case "INFO_REQUESTED":
      return (
        <>
          <TeamNote note={claim.infoRequested} />
          {files}
          <ReplyForm {...sending} />
          {listingDraft}
          {withdraw}
        </>
      );
    case "REJECTED":
      return (
        <>
          <TeamNote note={claim.decisionNote} />
          {/* ST-093: the files show either way; while appealable, new ones go with the appeal. */}
          {files}
          {claim.appealable && <AppealForm {...sending} />}
        </>
      );
    case "APPROVED":
      return <Approved claim={claim} locale={locale} />;
    case "SUBMITTED":
    case "IN_REVIEW":
    case "APPEALED":
      return (
        <>
          <TeamNote note={claim.decisionNote} />
          {files}
          {listingDraft}
          {withdraw}
        </>
      );
    default:
      return <Closed claim={claim} locale={locale} />;
  }
}

/**
 * DEC-059 item 3: a business created here isn't found until its owner publishes a branch. The claim
 * can be opened long after that, so its branches say whether it still holds (BUG-083); until they
 * are read, or when they can't be, nothing is said that may be wrong.
 */
function WhatToPublish({ businessId, locale }: { businessId: string; locale: Locale }) {
  const { read } = useBusinessBranches(businessId, locale);
  if (read?.status !== "found") return null;
  if (!read.value.every((branch) => PUBLISHABLE_STATUSES.has(branch.status))) return null;
  return <p>{tp(locale, "wp.claim.approvedUnpublished")}</p>;
}

function Approved({ claim, locale }: { claim: Claim; locale: Locale }) {
  return (
    <>
      {claim.claimType === "NEW_BUSINESS_VERIFICATION" && (
        <WhatToPublish businessId={claim.target.businessId} locale={locale} />
      )}
      <p>
        <Link href={businessPath(claim.target.businessId)}>
          {tp(locale, "wp.claim.openBusiness")}
        </Link>
      </p>
      {/* Last: under its heading, our own lines would read as part of the message. */}
      <TeamNote note={claim.decisionNote} />
    </>
  );
}

/** WITHDRAWN, EXPIRED, REVOKED: the state says what happened; a new claim can start. */
function Closed({ claim, locale }: { claim: Claim; locale: Locale }) {
  return (
    <>
      {claim.status === "REVOKED" && <SupportLink />}
      <p>
        <Link href={ONBOARDING_PATH}>{tp(locale, "wp.claim.startAgain")}</Link>
      </p>
    </>
  );
}
