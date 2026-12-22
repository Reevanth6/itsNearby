"use client";

import { useParams } from "next/navigation";
import { Suspense } from "react";
import { CatalogPage } from "@/components/provider/catalog/CatalogPage";

// SCR-WP-09, a branch's products and services (ST-053 slice e1). The ids are only in the URL; the
// filters are read from its query, so the page waits for it in a Suspense boundary.
export default function BranchCatalogPage() {
  const { branchId } = useParams<{ branchId: string }>();
  return (
    <Suspense>
      <CatalogPage branchId={branchId} />
    </Suspense>
  );
}
