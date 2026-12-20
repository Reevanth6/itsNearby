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
  EDITABLE_STATUSES,
  evidenceStatusText,
  evidenceTypeText,
  isRemovable,
  MAX_EVIDENCE,
} from "./claim-text";
import { ClaimsRefusalLine } from "./ClaimsRefusalLine";
import { EvidenceUpload } from "./EvidenceUpload";

// A claim's files (ST-053 slice f; design §27.2, §28.1 A9, §28.3 U33, U40): each with its type,
// status and date, "{n} of 5 files", Remove where API-40.19b allows it, and the upload while the
// claim takes files. No file is shown or opened here (Q7: no viewer).

type Props = { claim: Claim; onReload: () => void };

export function EvidenceSection({ claim, onReload }: Props) {
  const { locale } = useProviderLocale();
  // "File removed" is cleared by the next removal or upload, and said again after a removal, so it
  // never stands beside a later "Added" (architect review of slice f; U49, U58).
  const [removals, setRemovals] = useState(0);
  const [isRemovedSaid, setIsRemovedSaid] = useState(false);
  useEffect(() => {
    if (removals > 0) setIsRemovedSaid(true);
  }, [removals]);
  const isEditable = EDITABLE_STATUSES.has(claim.status);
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
      {isEditable && <p>{tp(locale, "wp.claim.evidence.need")}</p>}
      <p>{tp(locale, "wp.claim.evidence.count", { count: claim.evidence.length })}</p>
      {claim.evidence.length === 0 ? (
        <p>{tp(locale, "wp.claim.evidence.none")}</p>
      ) : (
        <ul>
          {claim.evidence.map((item) => (
            <EvidenceRow
              key={item.id}
              claim={claim}
              item={item}
              onRemoved={removed}
              onReload={onReload}
            />
          ))}
        </ul>
      )}
      <p role="status">{isRemovedSaid ? tp(locale, "wp.claim.evidence.removed") : ""}</p>
      {isEditable &&
        (claim.evidence.length < MAX_EVIDENCE ? (
          <EvidenceUpload claim={claim} onChanged={uploaded} />
        ) : (
          <p>{tp(locale, "wp.claim.evidence.full")}</p>
        ))}
    </section>
  );
}

type RowProps = {
  claim: Claim;
  item: ClaimEvidence;
  onRemoved: () => void;
  onReload: () => void;
};

function EvidenceRow({ claim, item, onRemoved, onReload }: RowProps) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<ClaimsRefusal | null>(null);
  const type = evidenceTypeText(item.evidenceType, locale);
  const guard = useCallGuard();
  const remove = async () => {
    setIsSending(true);
    setRefusal(null);
    const outcome = await removeEvidence(claim.id, item.id, guard());
    setIsSending(false);
    // removeEvidence counts a 404 as removed (§28.1); anything else refused keeps the file listed.
    if (outcome.status === "found") onRemoved();
    else setRefusal(outcome);
  };
  return (
    <li>
      {type} –{" "}
      {tp(locale, "wp.claim.evidence.added", {
        status: evidenceStatusText(item.status, locale),
        date: dateText(item.createdAt, locale),
      })}
      {isRemovable(claim, item) && (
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
