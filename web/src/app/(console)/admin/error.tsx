"use client";

import { FaultScreen } from "@/components/faults/FaultScreen";

/** A staff page that failed (ST-088), beside the console's menu and its account (BUG-063). */
export default function AdminFault({ error, reset }: { error: Error; reset: () => void }) {
  return <FaultScreen error={error} reset={reset} locale="en" homePath="/admin" mayLoseChanges />;
}
