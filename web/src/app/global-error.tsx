"use client";

import { usePathname } from "next/navigation";
import { FaultScreen } from "@/components/faults/FaultScreen";
import { homeOf } from "@/lib/faults/pages";
import "./globals.css";

/**
 * The last screen: a root layout failed, so this draws the whole page, <html> included (ST-088).
 * The address says which part of the site it was, and its language.
 */
export default function GlobalFault({ error, reset }: { error: Error; reset: () => void }) {
  const homePath = homeOf(usePathname());
  const locale = homePath === "/kn" ? "kn" : "en";
  const isConsole = homePath === "/admin" || homePath === "/provider";
  return (
    <html lang={locale}>
      <body>
        <FaultScreen
          error={error}
          reset={reset}
          locale={locale}
          homePath={homePath}
          mayLoseChanges={isConsole}
        />
      </body>
    </html>
  );
}
