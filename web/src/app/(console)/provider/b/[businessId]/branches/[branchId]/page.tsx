"use client";

import { useParams } from "next/navigation";
import { BranchPage } from "@/components/provider/branch/BranchPage";

// SCR-WP-06, a branch's details (ST-053 slice c1). The ids are only in the URL.
export default function BranchDetailsPage() {
  const { branchId } = useParams<{ branchId: string }>();
  return <BranchPage branchId={branchId} />;
}
