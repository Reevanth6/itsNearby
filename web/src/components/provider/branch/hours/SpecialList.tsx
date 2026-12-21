"use client";

import { useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import {
  addSpecialHours,
  OVERLAP_CODE,
  removeSpecialHours,
  type SpecialHoursRow,
} from "@/lib/branch-hours-api";
import type { BranchOutcome, BranchRefusal } from "@/lib/branches-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { dateText } from "@/lib/hours-text";
import type { Locale } from "@/lib/i18n";
import { useProviderLocale } from "../../ProviderLocale";
import { BranchRefusalLine } from "../BranchRefusalLine";
import type { BranchWrites } from "../useBranchWrites";
import { rangeText } from "./DayFieldset";
import { specialKeys } from "./special-add";
import { hasStarted } from "./special-form";

// The branch's holidays and special hours from today on (ST-053 slice d; design §36.3, §36.8 item
// 4; AC-d6; architect D-A2; security S-71, S-72). A row from today on is deleted, with Undo (a new
// add); one that has started is ended early, with no Undo. Each change reads the schedule again,
// as it moves the branch version (D-A1). Notes are shown isolated (<bdi>, S-71).

export const KIND_LABELS: Readonly<Record<string, ProviderCopyKey>> = {
  CLOSED: "wp.special.kind.CLOSED",
  SPECIAL_HOURS: "wp.special.kind.SPECIAL_HOURS",
  EMERGENCY_ONLY: "wp.special.kind.EMERGENCY_ONLY",
};

type Props = {
  branchId: string;
  rows: readonly SpecialHoursRow[];
  today: string;
  writes: BranchWrites;
  /** Reads the schedule again under the write's guard. */
  refresh: (guard: CallGuard) => Promise<void>;
  onReload: () => void;
};

type Notice = { line: ProviderCopyKey; undo: SpecialHoursRow | null };

export function SpecialList(props: Props) {
  const { locale } = useProviderLocale();
  const { branchId } = props;
  const [notice, setNotice] = useState<Notice | null>(null);
  const [refusal, setRefusal] = useState<BranchRefusal | null>(null);
  const keys = useRef(specialKeys());
  const isSending = props.writes.sending === "special";
  const settle = (outcome: BranchOutcome<unknown> | null, next: Notice) => {
    if (outcome === null) return;
    if (outcome.status === "found") setNotice(next);
    else setRefusal(outcome);
  };
  const remove = async (row: SpecialHoursRow) => {
    setNotice(null);
    setRefusal(null);
    const started = hasStarted(row, props.today);
    const outcome = await props.writes.run("special", async (guard) => {
      const sent = await removeSpecialHours(branchId, row.id, guard);
      // A retry whose answer was lost: deleted (404), or ended early and now wholly past (409).
      const isDone =
        sent.status === "found" ||
        sent.status === "not-found" ||
        (sent.status === "refused" && sent.code === OVERLAP_CODE);
      if (!isDone) return sent;
      await props.refresh(guard);
      return { status: "found" as const, value: null };
    });
    settle(
      outcome,
      started
        ? { line: "wp.special.ended", undo: null }
        : { line: "wp.special.deleted", undo: row },
    );
  };
  const undo = async (row: SpecialHoursRow) => {
    setNotice(null);
    setRefusal(null);
    const { dateFrom, dateTo, kind, opensAt, closesAt, note } = row;
    const added = { dateFrom, dateTo, kind, opensAt, closesAt, note };
    const outcome = await props.writes.run("special", async (guard) => {
      const sent = await addSpecialHours(
        branchId,
        added,
        keys.current.keyFor(branchId, added),
        guard,
      );
      keys.current.settle(branchId, sent);
      if (sent.status === "found") await props.refresh(guard);
      return sent;
    });
    settle(outcome, { line: "wp.special.restored", undo: null });
  };
  return (
    <>
      {props.rows.length === 0 ? (
        <p>{tp(locale, "wp.special.none")}</p>
      ) : (
        <ul className="special-rows">
          {props.rows.map((row) => {
            const dates = datesText(locale, row);
            const started = hasStarted(row, props.today);
            return (
              <li key={row.id}>
                <SpecialRowText locale={locale} row={row} dates={dates} />
                <button
                  type="button"
                  disabled={props.writes.sending !== null}
                  onClick={() => void remove(row)}
                >
                  {tp(locale, started ? "wp.special.end" : "wp.special.delete", { dates })}
                </button>
              </li>
            );
          })}
        </ul>
      )}
      <div role="status">
        {notice !== null && (
          <p>
            {tp(locale, notice.line)}{" "}
            {notice.undo !== null && (
              <button type="button" disabled={isSending} onClick={() => void undo(notice.undo!)}>
                {tp(locale, "wp.special.undo")}
              </button>
            )}
          </p>
        )}
      </div>
      <SpecialRefusal refusal={refusal} onReload={props.onReload} />
    </>
  );
}

function SpecialRowText(props: { locale: Locale; row: SpecialHoursRow; dates: string }) {
  const { locale, row } = props;
  const hours =
    row.opensAt === null || row.closesAt === null
      ? null
      : rangeText(locale, { opensAt: row.opensAt, closesAt: row.closesAt });
  return (
    <span>
      {props.dates}: {tp(locale, KIND_LABELS[row.kind] ?? "wp.special.kind.other")}
      {hours !== null && `, ${hours}`}
      {row.note !== null && (
        <>
          {" – "}
          <bdi>{row.note}</bdi>
        </>
      )}
    </span>
  );
}

/** "26 Jan" or "24 Oct to 26 Oct". */
export function datesText(locale: Locale, row: Pick<SpecialHoursRow, "dateFrom" | "dateTo">) {
  const from = dateText(locale, row.dateFrom);
  if (row.dateTo === row.dateFrom) return from;
  return tp(locale, "wp.special.dateRange", { from, to: dateText(locale, row.dateTo) });
}

/** A refused change; an add back refused for a limit or an overlap added meanwhile says so. */
function SpecialRefusal(props: { refusal: BranchRefusal | null; onReload: () => void }) {
  const { locale } = useProviderLocale();
  const { refusal } = props;
  if (refusal?.status === "refused" && refusal.code === OVERLAP_CODE)
    return <p role="alert">{tp(locale, "wp.special.result.overlap")}</p>;
  if (refusal?.status === "refused" && refusal.code === "special_hours_limit_reached")
    return <p role="alert">{tp(locale, "wp.special.result.limit")}</p>;
  return <BranchRefusalLine refusal={refusal} onReload={props.onReload} />;
}
