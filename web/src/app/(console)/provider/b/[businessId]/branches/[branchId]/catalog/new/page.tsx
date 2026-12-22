"use client";

import { useParams } from "next/navigation";
import { OfferEditorPage } from "@/components/provider/catalog/editor/OfferEditorPage";

// SCR-WP-10, adding a product or service to a branch (ST-053 slice e2). The ids are only in the
// URL; nothing is read from its query (S-93).
export default function NewOfferPage() {
  const { branchId } = useParams<{ branchId: string }>();
  return <OfferEditorPage branchId={branchId} />;
}
