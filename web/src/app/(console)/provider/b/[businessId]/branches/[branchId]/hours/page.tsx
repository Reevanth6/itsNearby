"use client";

import { useParams } from "next/navigation";
import { HoursPage } from "@/components/provider/branch/hours/HoursPage";

// SCR-WP-07, a branch's hours, holidays and special hours (ST-053 slice d). The ids are only in
// the URL.
export default function BranchHoursPage() {
  const { branchId } = useParams<{ branchId: string }>();
  return <HoursPage branchId={branchId} />;
}
