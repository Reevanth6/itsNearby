"use client";

import { useParams } from "next/navigation";
import { StatusPage } from "@/components/provider/branch/hours/StatusPage";

// SCR-WP-08, a branch's live status (ST-053 slice d). The ids are only in the URL.
export default function BranchStatusPage() {
  const { branchId } = useParams<{ branchId: string }>();
  return <StatusPage branchId={branchId} />;
}
