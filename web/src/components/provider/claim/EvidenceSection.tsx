"use client";

import { useEffect, useState } from "react";
import {
  removeEvidence,
  type Claim,
  type ClaimEvidence,
  type ClaimsRefusal,
} from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import { useProviderLocale } from "../ProviderLocale";
import { useCallGuard } from "../use-call-guard";
import { useIsOnline } from "../useIsOnline";
import {
  dateText,
  evidenceStatusText,
  evidenceTypeText,
  isDeleted,
  isInRound,
  MAX_EVIDENCE,
  roundFiles,
  takesFiles,
  takesWorkPhoto,
} from "./claim-text";
import { ClaimsRefusalLine } from "./ClaimsRefusalLine";
import { EvidenceUpload } from "./EvidenceUpload";

// A claim's files (ST-053 slice f; design §27.2, §28.1 A9, §28.3 U33, U40): each with its type,
// status and date, "{n} of 5" for the open round, Remove where API-40.19b allows it, and the upload
// while the claim takes files. No file is shown or opened here (Q7: no viewer). ST-093 (DEC-066):
// each draft, reply and appeal holds its own 5, so the count and the limit are the round's.

type Props = {
  claim: Claim;
  onReload: () => void;
  /** Called with true when an upload or a removal starts, and once with false when it ends. */
  onBusy: (isBusy: boolean) => void;
};

export function EvidenceSection({ claim, onReload, onBusy }: Props) {
  const { locale } = useProviderLocale();
  // "File removed" is cleared by the next removal or upload, and said again after a removal, so it
  // never stands beside a later "Added" (architect review of slice f; U49, U58).
  const [removals, setRemovals] = useState(0);
  const [isRemovedSaid, setIsRemovedSaid] = useState(false);
  useEffect(() => {
    if (removals > 0) setIsRemovedSaid(true);
  }, [removals]);
  const isEditable = takesFiles(claim);
  const inRound = roundFiles(claim).length;
  const removed = () => {
    setIsRemovedSaid(false);
    setRemovals((count) => count + 1);
    onReload();
  };
  const uploaded = () => {
    setIsRemovedSaid(false);
    onReload();
  };
  return (
    <section aria-labelledby="claim-evidence">
      <h2 id="claim-evidence">{tp(locale, "wp.claim.evidence.title")}</h2>
      {isEditable && <RoundLines claim={claim} inRound={inRound} />}
      {claim.evidence.length === 0 ? (
        <p>{tp(locale, isEditable ? "wp.claim.evidence.none" : "wp.claim.evidence.noneKept")}</p>
      ) : (
        <ul className="claim-files">
          {claim.evidence.map((item) => (
            <EvidenceRow
              key={item.id}
              claim={claim}
              item={item}
              onRemoved={removed}
              onBusy={onBusy}
              onReload={onReload}
            />
          ))}
        </ul>
      )}
      <p role="status">{isRemovedSaid ? tp(locale, "wp.claim.evidence.removed") : ""}</p>
      {isEditable &&
        (inRound < MAX_EVIDENCE ? (
          <EvidenceUpload claim={claim} onChanged={uploaded} onBusy={onBusy} />
        ) : (
          <p>{tp(locale, fullKeyOf(claim.status))}</p>
        ))}
    </section>
  );
}

/** The round's "full" line: a draft's 5 in all, or a reply's or an appeal's 5 new (W-UX4). */
function fullKeyOf(status: string) {
  if (status === "DRAFT") return "wp.claim.evidence.full";
  return status === "REJECTED" ? "wp.claim.evidence.fullAppeal" : "wp.claim.evidence.fullReply";
}

/**
 * What the round takes, and how much of it is used. A draft counts every file; a reply or an
 * appeal its new ones, as a claim can hold more than 5 files in all (DEC-066 items 2 and 4). A
 * claim that takes no files shows no count.
 */
function RoundLines({ claim, inRound }: { claim: Claim; inRound: number }) {
  const { locale } = useProviderLocale();
  if (claim.status === "DRAFT")
    return (
      <>
        <p>
          {tp(
            locale,
            takesWorkPhoto(claim) ? "wp.claim.evidence.needOrWork" : "wp.claim.evidence.need",
          )}
        </p>
        <p>{tp(locale, "wp.claim.evidence.count", { count: inRound })}</p>
      </>
    );
  return (
    <>
      <p>
        {tp(
          locale,
          claim.status === "REJECTED"
            ? "wp.claim.evidence.needAppeal"
            : "wp.claim.evidence.needReply",
        )}
      </p>
      <p>{tp(locale, "wp.claim.evidence.countNew", { count: inRound })}</p>
    </>
  );
}

type RowProps = {
  claim: Claim;
  item: ClaimEvidence;
  onRemoved: () => void;
  onReload: () => void;
  onBusy: (isBusy: boolean) => void;
};

function EvidenceRow({ claim, item, onRemoved, onReload, onBusy }: RowProps) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<ClaimsRefusal | null>(null);
  const type = evidenceTypeText(item.evidenceType, locale);
  const guard = useCallGuard();
  const remove = async () => {
    setIsSending(true);
    setRefusal(null);
    onBusy(true);
    const outcome = await removeEvidence(claim.id, item.id, guard());
    onBusy(false);
    setIsSending(false);
    // removeEvidence counts a 404 as removed (§28.1); anything else refused keeps the file listed.
    if (outcome.status === "found") {
      onRemoved();
      return;
    }
    setRefusal(outcome);
    // S-7: with no answer the file may be gone, so the claim is read again.
    if (outcome.status === "offline" || outcome.status === "unavailable") onReload();
  };
  return (
    <li>
      <span>
        {type} –{" "}
        {/* W-UX3: a reply's or an appeal's new files are named, beside the files sent before. */}
        {isInRound(claim, item) && claim.status !== "DRAFT" && (
          <>{tp(locale, "wp.claim.evidence.new")} </>
        )}
        {isDeleted(item)
          ? tp(locale, "wp.claim.evidence.deleted")
          : tp(locale, "wp.claim.evidence.added", {
              status: evidenceStatusText(item.status, locale),
              date: dateText(item.createdAt, locale),
            })}
      </span>
      {isInRound(claim, item) && (
        <button
          type="button"
          aria-label={tp(locale, "wp.claim.evidence.removeLabel", { type })}
          disabled={isSending || !isOnline}
          aria-busy={isSending}
          onClick={() => void remove()}
        >
          {tp(locale, "wp.claim.evidence.remove")}
        </button>
      )}
      <ClaimsRefusalLine
        refusal={refusal}
        codes={{ conflict: { key: "wp.claim.evidence.removeSeen" } }}
        onReload={onReload}
      />
    </li>
  );
}
