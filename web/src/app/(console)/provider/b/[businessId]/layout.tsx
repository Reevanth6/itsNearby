"use client";

import { useParams } from "next/navigation";
import type { ReactNode } from "react";
import { ProviderShell } from "@/components/provider/ProviderShell";

// One business's pages, in its shell (ST-053 slice b; design §17.3). The id is only in the URL.
export default function BusinessLayout({ children }: { children: ReactNode }) {
  const { businessId } = useParams<{ businessId: string }>();
  return <ProviderShell businessId={businessId}>{children}</ProviderShell>;
}
