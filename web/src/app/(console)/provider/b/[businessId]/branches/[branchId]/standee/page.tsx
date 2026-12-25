"use client";

import { useParams } from "next/navigation";
import { StandeePage } from "@/components/provider/standee/StandeePage";

// A branch's QR standee (ST-098). The ids are only in the URL.
export default function BranchStandeePage() {
  const { branchId } = useParams<{ branchId: string }>();
  return <StandeePage branchId={branchId} />;
}
