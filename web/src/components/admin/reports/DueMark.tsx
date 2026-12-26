import { useState } from "react";
import { when } from "@/components/admin/branches/format";
import type { ReportSummary } from "@/lib/report-admin-api";
import { nearnessOf } from "./labels";

/** An open case's deadline, and how near it is (ST-071). */
export function DueMark({ report }: { report: ReportSummary }) {
  const [now] = useState(() => Date.now());
  const nearness = nearnessOf(report, now);
  return (
    <>
      {when(report.dueAt)}
      {nearness !== null && (
        <>
          {" "}
          <span className={`state ${nearness.tone}`}>{nearness.text}</span>
        </>
      )}
    </>
  );
}
