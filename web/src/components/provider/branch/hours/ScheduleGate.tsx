"use client";

import { usePathname } from "next/navigation";
import type { ReactNode } from "react";
import { readSchedule, type BranchSchedule } from "@/lib/branch-hours-api";
import type { BranchSummary } from "@/lib/provider-api";
import { useKeyedRead } from "./useKeyedRead";
import { useProviderLocale } from "../../ProviderLocale";
import { LoadingState } from "../../ProviderParts";
import { ProviderRefusalNotice } from "../../ProviderRefusalNotice";
import { useBusiness } from "../../useProviderBusiness";
import { useBusinessBranches } from "../useBusinessBranches";

// What the hours and live-status pages start from (ST-053 slice d; design §36.8 item 1; S-57,
// S-69): the branch's schedule, which holds no address, and API-40.6b's list for the route's
// business. The schedule names no business, so a branch missing from that list is not found.

export type Gated = {
  schedule: BranchSchedule;
  /** The branch as 40.6b lists it: its status and names. */
  summary: BranchSummary;
  /** The business's branches the caller holds a role on (the bulk add's only targets, S-70). */
  branches: BranchSummary[];
  reads: ReturnType<typeof useKeyedRead<BranchSchedule>>;
};

export function ScheduleGate(props: { branchId: string; render: (gated: Gated) => ReactNode }) {
  const { business } = useBusiness();
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  const reads = useKeyedRead(props.branchId, readSchedule);
  const list = useBusinessBranches(business.id, locale);
  const retry = () => {
    reads.reload();
    list.reload();
  };
  if (reads.read === null || list.read === null) return <LoadingState onRetry={retry} />;
  const notice = (refusal: Parameters<typeof ProviderRefusalNotice>[0]["refusal"]) => (
    <ProviderRefusalNotice refusal={refusal} returnTo={pathname} onRetry={retry} />
  );
  const read = reads.read;
  const listed = list.read;
  if (read.status !== "found") return notice(read);
  if (listed.status !== "found") return notice(listed);
  const summary = listed.value.find((branch) => branch.id === props.branchId);
  if (summary === undefined) return notice({ status: "not-found" });
  return props.render({ schedule: read.value, summary, branches: listed.value, reads });
}
