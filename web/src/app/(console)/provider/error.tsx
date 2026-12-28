"use client";

import { FaultScreen } from "@/components/faults/FaultScreen";
import { useProviderLocale } from "@/components/provider/ProviderLocale";
import { PlainHeader } from "@/components/provider/ProviderParts";

/**
 * A provider page that failed (ST-088), in the language the person chose for these pages. It keeps
 * a header: "home" may lead straight back here, and the person must be able to sign out (BUG-063).
 */
export default function ProviderFault({ error, reset }: { error: Error; reset: () => void }) {
  const { locale } = useProviderLocale();
  return (
    <>
      <PlainHeader />
      <FaultScreen
        error={error}
        reset={reset}
        locale={locale}
        homePath="/provider"
        mayLoseChanges
      />
    </>
  );
}
