"use client";

import { useParams } from "next/navigation";
import { DecisionArea, FlaggedItemPage } from "@/components/admin/branches/FlaggedItemPage";
import { when } from "@/components/admin/branches/format";
import {
  LOCATION_COPY,
  REASON_LABELS,
  STATUS_LABELS,
  labelOf,
  variantOf,
} from "@/components/admin/branches/labels";
import { LocationDecisionForm } from "@/components/admin/branches/LocationDecisionForm";
import { LocationChanges, LocationTable } from "@/components/admin/branches/LocationDetails";
import { locationPath } from "@/components/admin/branches/paths";
import { useFlaggedItem, type FlaggedItem } from "@/components/admin/branches/useFlaggedItem";
import { findLocation, type LocationItem } from "@/lib/branch-review-api";

// ST-051 slice 5 (§26.4, §29, §31): one flagged shop location, its current and proposed points,
// and the staff decision. The API decides who may act; this page only shows what it answers.

export default function LocationCheckPage() {
  const { branchId } = useParams<{ branchId: string }>();
  const flagged = useFlaggedItem("locations", branchId, findLocation);
  const pagePath = locationPath(branchId);
  return (
    <FlaggedItemPage flagged={flagged} pagePath={pagePath}>
      {(item) => <LocationCheck item={item} flagged={flagged} pagePath={pagePath} />}
    </FlaggedItemPage>
  );
}

type Props = {
  item: LocationItem;
  flagged: FlaggedItem<LocationItem>;
  pagePath: string;
};

function LocationCheck({ item, flagged, pagePath }: Props) {
  const copy = LOCATION_COPY[variantOf(item.status)];
  const savedLine =
    flagged.saved === null ? null : flagged.saved === "CLEAR" ? copy.doneClear : copy.doneReject;
  return (
    <>
      <dl>
        <dt>Reason</dt>
        <dd>{labelOf(REASON_LABELS, item.reason)}</dd>
        <dt>Flagged on</dt>
        <dd>{when(item.flaggedSince)}</dd>
        <dt>Status</dt>
        <dd>{labelOf(STATUS_LABELS, item.status)}</dd>
      </dl>
      <p>{copy.context}</p>
      <LocationTable item={item} />
      <LocationChanges item={item} />
      <DecisionArea
        flagged={flagged}
        pagePath={pagePath}
        savedLine={savedLine}
        form={
          <LocationDecisionForm
            variant={variantOf(item.status)}
            isSending={flagged.isSending}
            onDecide={(decision) => flagged.send(item, decision)}
          />
        }
      />
    </>
  );
}
