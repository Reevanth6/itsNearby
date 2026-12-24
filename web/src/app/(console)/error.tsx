"use client";

import { usePathname } from "next/navigation";
import { FaultScreen } from "@/components/faults/FaultScreen";
import { homeOf } from "@/lib/faults/pages";

/**
 * An admin page that failed, or the provider pages' own layout (ST-088). In English, as the
 * consoles' frame is.
 */
export default function ConsoleFault({ error, reset }: { error: Error; reset: () => void }) {
  const homePath = homeOf(usePathname());
  return <FaultScreen error={error} reset={reset} locale="en" homePath={homePath} mayLoseChanges />;
}
