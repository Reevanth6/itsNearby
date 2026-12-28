"use client";

import { usePathname } from "next/navigation";
import { FaultScreen } from "@/components/faults/FaultScreen";
import { homeOf } from "@/lib/faults/pages";

/**
 * The frame of either console that failed, its header with it (ST-088): a page that fails has a
 * screen of its own beside the header. In English, as the consoles' frame is.
 */
export default function ConsoleFault({ error, reset }: { error: Error; reset: () => void }) {
  const homePath = homeOf(usePathname());
  return <FaultScreen error={error} reset={reset} locale="en" homePath={homePath} mayLoseChanges />;
}
