"use client";

import { useParams } from "next/navigation";
import { ClaimPage } from "@/components/provider/claim/ClaimPage";

// SCR-WP-03, a claim's status and actions (ST-053 slice f). The id is only in the URL.
export default function ClaimStatusPage() {
  const { claimId } = useParams<{ claimId: string }>();
  return <ClaimPage claimId={claimId} />;
}
