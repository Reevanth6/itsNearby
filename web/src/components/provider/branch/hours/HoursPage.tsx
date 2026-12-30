"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import { OPENING, readSchedule, SCHEDULE_KINDS, type HoursAnswer } from "@/lib/branch-hours-api";
import { tpAs } from "@/lib/business-kind";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { branchName } from "../../attention";
import { useBusinessWords } from "../../business-words";
import { branchPath, catalogPath } from "../../paths";
import { useProviderLocale } from "../../ProviderLocale";
import { usePageTitle } from "../../ProviderParts";
import { businessName, isKannadaName } from "../../ProviderShell";
import { isSuspended, ReadOnlyWhile, SuspendedBranchNotice } from "../../suspension";
import { useBusiness } from "../../useProviderBusiness";
import { useBranchWrites } from "../useBranchWrites";
import { hasKind } from "./hours-form";
import { ScheduleGate, type Gated } from "./ScheduleGate";
import { otherTargets } from "./special-add";
import { todayInIndia } from "./special-form";
import { SpecialAddForm } from "./SpecialAddForm";
import { SpecialList } from "./SpecialList";
import { WeekSection } from "./WeekSection";

// SCR-WP-07, a branch's hours, holidays and special hours (ST-053 slice d; design §12, §36,
// §36.8). One write at a time across the page, each with the version it read (m1); a holiday's
// write reads the schedule again for the version it moved (D-A1).

const ADD_KIND: Readonly<Record<string, ProviderCopyKey>> = {
  SERVICE: "wp.hours.addKind.SERVICE",
  EMERGENCY: "wp.hours.addKind.EMERGENCY",
};

export function HoursPage({ branchId }: { branchId: string }) {
  return (
    <ScheduleGate
      branchId={branchId}
      // A new tree for another branch: nothing typed for one is kept for the next (m6).
      render={(gated) => <HoursDetails key={branchId} {...gated} />}
    />
  );
}

function HoursDetails({ schedule, summary, branches, reads }: Gated) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const { kind: ownKind } = useBusinessWords();
  const writes = useBranchWrites();
  const branchId = schedule.branchId;
  const version = useRef(schedule.version);
  useEffect(() => {
    version.current = schedule.version;
  }, [schedule.version]);
  const [kinds, setKinds] = useState(() =>
    SCHEDULE_KINDS.filter((kind) => kind === OPENING || hasKind(schedule.regularHours, kind)),
  );
  const name = branchName(summary, locale);
  usePageTitle(
    tp(locale, "wp.hours.pageTitle", { branch: name, business: businessName(business, locale) }),
  );
  const today = todayInIndia(new Date());
  const keep = (answer: HoursAnswer) => reads.replace({ ...schedule, ...answer });
  const refresh = async (guard: CallGuard) => {
    const latest = await readSchedule(branchId, guard);
    if (latest.status === "found") reads.replace(latest.value);
  };
  const current = { id: branchId, name };
  const others = otherTargets(
    branches.map((branch) => ({ id: branch.id, name: branchName(branch, locale) })),
    branchId,
  );
  return (
    <>
      <p>
        <Link href={branchPath(business.id, branchId)}>
          {tp(locale, "wp.hours.back", { branch: name })}
        </Link>
        {" · "}
        <Link href={catalogPath(business.id, branchId)}>
          {tpAs(locale, ownKind, "wp.catalog.title")}
        </Link>
      </p>
      <h1>
        {tp(locale, "wp.hours.title")}:{" "}
        <span lang={isKannadaName(summary.nameKn, locale) ? "kn" : undefined}>{name}</span>
      </h1>
      <SuspendedBranchNotice business={business} branchStatus={summary.status} />
      <ReadOnlyWhile isPaused={isSuspended(business, summary.status)}>
        {kinds.map((kind) => (
          <WeekSection
            key={kind}
            kind={kind}
            saved={schedule.regularHours}
            reloads={reads.reloads}
            writes={writes}
            current={() => ({ id: branchId, version: version.current })}
            onSaved={keep}
            onReload={reads.reload}
          />
        ))}
        <div className="hours-copy hours-kinds">
          {SCHEDULE_KINDS.filter((kind) => !kinds.includes(kind)).map((kind) => (
            <button
              key={kind}
              type="button"
              onClick={() =>
                setKinds(SCHEDULE_KINDS.filter((shown) => shown === kind || kinds.includes(shown)))
              }
            >
              {tp(locale, ADD_KIND[kind]!)}
            </button>
          ))}
        </div>
        <section aria-labelledby="special">
          <h2 id="special">{tp(locale, "wp.special.title")}</h2>
          <SpecialList
            branchId={branchId}
            rows={schedule.specialHours}
            today={today}
            writes={writes}
            refresh={refresh}
            onReload={reads.reload}
          />
          <SpecialAddForm
            current={current}
            others={others}
            otherCount={new Set(branches.map((branch) => branch.id)).size - 1}
            today={today}
            writes={writes}
            refresh={refresh}
          />
        </section>
      </ReadOnlyWhile>
    </>
  );
}
