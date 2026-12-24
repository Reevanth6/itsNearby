"use client";

import Link from "next/link";
import { tp } from "@/lib/copy-provider";
import { ScheduleGate, type Gated } from "./ScheduleGate";
import { StatusPanel } from "./StatusPanel";
import { branchName } from "../../attention";
import { branchPath } from "../../paths";
import { useProviderLocale } from "../../ProviderLocale";
import { usePageTitle } from "../../ProviderParts";
import { businessName, isKannadaName } from "../../ProviderShell";
import { SuspendedBranchNotice } from "../../suspension";
import { useBusiness } from "../../useProviderBusiness";

// SCR-WP-08, a branch's live status (ST-053 slice d; design §12, §36.4). Its controls are
// StatusPanel's, which the overview shows too.

export function StatusPage({ branchId }: { branchId: string }) {
  return (
    <ScheduleGate
      branchId={branchId}
      render={(gated) => <StatusDetails key={branchId} {...gated} />}
    />
  );
}

function StatusDetails({ schedule, summary, reads }: Gated) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const name = branchName(summary, locale);
  usePageTitle(
    tp(locale, "wp.status.pageTitle", { branch: name, business: businessName(business, locale) }),
  );
  return (
    <>
      <p>
        <Link href={branchPath(business.id, schedule.branchId)}>
          {tp(locale, "wp.hours.back", { branch: name })}
        </Link>
      </p>
      <h1>
        {tp(locale, "wp.status.title")}:{" "}
        <span lang={isKannadaName(summary.nameKn, locale) ? "kn" : undefined}>{name}</span>
      </h1>
      <SuspendedBranchNotice business={business} branchStatus={summary.status} />
      <div className="card-section">
        <StatusPanel schedule={schedule} summary={summary} reads={reads} />
      </div>
    </>
  );
}
