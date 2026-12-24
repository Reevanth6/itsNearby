"use client";

import { useEffect, useState } from "react";
import { typedTexts } from "@/lib/faults/describe";
import { reportFault, startReporting } from "@/lib/faults/report";

/** For an error screen: reports what brought the person to it, once for each error. */
export function useFaultReport(error: Error): void {
  // Read while this screen is drawn, when the failed page and its fields are still there: by the
  // time the effect runs they are gone, and a word typed in one could be taken for a name of ours.
  // Don't move it into the effect.
  const [typed] = useState(typedTexts);
  useEffect(() => {
    // The layout that starts reporting may be what failed.
    startReporting();
    reportFault("render", error, typed);
  }, [error, typed]);
}
