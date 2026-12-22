"use client";

import { useParams } from "next/navigation";
import { OfferEditPage } from "@/components/provider/catalog/editor/OfferEditPage";

// SCR-WP-10, editing a product or service of a branch (ST-053 slice e3a). The ids are only in the
// URL's path; nothing is read from its query (S-93).
export default function EditOfferPage() {
  const { branchId, offerId } = useParams<{ branchId: string; offerId: string }>();
  return <OfferEditPage branchId={branchId} offerId={offerId} />;
}
