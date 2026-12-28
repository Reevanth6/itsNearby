"use client";

import { usePathname } from "next/navigation";
import { useId, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import {
  clearLiveStatus,
  IN_PROGRESS_CODE,
  LIVE_STATUSES,
  NOT_ALLOWED_CODE,
  readLiveStatusOptions,
  readSchedule,
  setLiveStatus,
  type BranchSchedule,
  type LiveStatusLength,
  type LiveStatusOptions,
} from "@/lib/branch-hours-api";
import type { BranchOutcome, BranchRefusal } from "@/lib/branches-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { useProviderLocale } from "../../ProviderLocale";
import { ProviderRefusalNotice } from "../../ProviderRefusalNotice";
import { useBusiness } from "../../useProviderBusiness";
import { useBranchWrites } from "../useBranchWrites";
import { endTimeOf } from "./end-time";
import type { Gated } from "./ScheduleGate";
import { blockReasonOf, endOf, statusKeyKeeper, statusLineOf } from "./status-form";
import type { StatusLine } from "./status-form";
import { StatusRefusal } from "./StatusRefusal";
import { useKeyedRead } from "./useKeyedRead";
import { useLiveClock } from "./useLiveClock";

// A branch's live status, on its own page (SCR-WP-08) and on the overview (ST-097a; ST-053 slice d;
// design §12, §36.4, §36.8 item 8; AC-d9 to AC-d13; UX M7, N11, q7; architect D-A3, D-A7, D-A8). A
// set names the tag it read and keeps its key until an answer; a clear, a 412 and a 422 read the
// schedule again, for what is true now. The lengths fold away under the one chosen, which its line
// names.

const UNTIL_CLOSING = "closing";
const HOUR_MS = 3_600_000;
const OPTIONS = "options";

type Length = number | typeof UNTIL_CLOSING;

export const STATUS_LABELS: Readonly<Record<string, ProviderCopyKey>> = {
  AVAILABLE: "wp.status.AVAILABLE",
  BUSY: "wp.status.BUSY",
  UNAVAILABLE: "wp.status.UNAVAILABLE",
};

/** Each status's colour once set, beside its name and `aria-pressed` (UX-DS-01). */
const TONES: Readonly<Record<string, string>> = {
  AVAILABLE: "good",
  BUSY: "careful",
  UNAVAILABLE: "bad",
};

export type PanelProps = Pick<Gated, "schedule" | "summary" | "reads">;

const readOptions = (_: string, guard: CallGuard) => readLiveStatusOptions(guard);

export function StatusPanel({ schedule, summary, reads }: PanelProps) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const writes = useBranchWrites();
  const options = useKeyedRead(OPTIONS, readOptions);
  const keys = useRef(statusKeyKeeper());
  const [length, setLength] = useState<Length | null>(null);
  const [refusal, setRefusal] = useState<BranchRefusal | null>(null);
  const [result, setResult] = useState<ProviderCopyKey | null>(null);
  // A re-read while a write is on its way could land after the write's answer and undo it.
  const clock = useLiveClock(schedule, () => {
    if (writes.sending === null) reads.reload();
  });
  const { liveStatus, branchId } = schedule;
  const line = statusLineOf(liveStatus, clock.now, clock.expiry);
  const blocked = blockReasonOf({
    managementStatus: business.managementStatus,
    operationalStatus: business.operationalStatus,
    branchStatus: summary.status,
    isOnline: clock.isOnline,
  });
  const found = options.read?.status === "found" ? options.read.value : null;
  // "Until closing" chosen before the branch closed falls back to the default length.
  const isClosingGone = length === UNTIL_CLOSING && schedule.untilClosingEndsAt === null;
  const chosen = (isClosingGone ? null : length) ?? found?.defaultHours ?? null;
  const reread = async (guard: CallGuard) => {
    const latest = await readSchedule(branchId, guard);
    if (latest.status === "found") reads.replace(latest.value);
  };
  const begin = () => {
    setRefusal(null);
    setResult(null);
    return { branchId, liveStatusTag: schedule.liveStatusTag };
  };
  const settle = (outcome: BranchOutcome<unknown> | null, done: ProviderCopyKey) => {
    if (outcome === null) return;
    if (outcome.status === "found") setResult(done);
    else setRefusal(outcome);
  };
  const set = async (status: string, chosenLength: Length) => {
    const read = begin();
    const lengthAsked: LiveStatusLength =
      chosenLength === UNTIL_CLOSING ? { until: "CLOSING" } : { durationHours: chosenLength };
    const asked = { status, ...lengthAsked };
    const key = keys.current.keyFor(read.liveStatusTag, JSON.stringify(asked));
    const outcome = await writes.run("status", async (guard) => {
      const sent = await setLiveStatus(read, asked, key, guard);
      if (
        sent.status === "conflict" ||
        (sent.status === "refused" && sent.code === NOT_ALLOWED_CODE)
      )
        await reread(guard);
      return sent;
    });
    if (outcome !== null && !isUnanswered(outcome)) keys.current.forget();
    if (outcome?.status === "found") {
      const { setAt, expiresAt, tag } = outcome.value;
      clock.answered(tag, Date.parse(expiresAt) - Date.parse(setAt));
      const shown = { status: outcome.value.status, setAt, expiresAt, isCurrent: true };
      reads.replace({ ...schedule, liveStatus: shown, liveStatusTag: tag });
    }
    settle(outcome, "wp.status.set");
  };
  const clear = async () => {
    const read = begin();
    const outcome = await writes.run("status", async (guard) => {
      const sent = await clearLiveStatus(read, guard);
      // D-A3: the tag moved, and a 204 names none; after a 412, the page shows what changed.
      if (sent.status === "found" || sent.status === "conflict") await reread(guard);
      return sent;
    });
    settle(outcome, "wp.status.cleared");
  };
  const isSending = writes.sending !== null;
  return (
    <>
      <CurrentLine locale={locale} schedule={schedule} line={line} now={clock.now} />
      {blocked !== null ? (
        <p role="note">{tp(locale, blocked)}</p>
      ) : (
        <>
          <div className="status-buttons">
            {LIVE_STATUSES.map((status) => (
              <button
                key={status}
                type="button"
                className={`status-button ${TONES[status]}`}
                aria-pressed={line === "current" && liveStatus?.status === status}
                aria-busy={writes.sending === "status"}
                disabled={isSending || chosen === null}
                onClick={() => void set(status, chosen!)}
              >
                {tp(locale, labelOf(status))}
              </button>
            ))}
          </div>
          <LengthChoice
            schedule={schedule}
            options={found}
            optionsRefusal={options.read?.status === "found" ? null : options.read}
            onRetry={options.reload}
            chosen={chosen}
            now={clock.now}
            isDisabled={isSending}
            onChoose={setLength}
          />
        </>
      )}
      {/* D-A7: a status left from before a closure can always be taken down. */}
      {liveStatus !== null && (
        <button type="button" disabled={isSending} onClick={() => void clear()}>
          {tp(locale, "wp.status.clear")}
        </button>
      )}
      <p role="status">{resultText(locale, result, schedule, clock.now)}</p>
      <StatusRefusal refusal={refusal} onReload={reads.reload} />
    </>
  );
}

function resultText(
  locale: Locale,
  result: ProviderCopyKey | null,
  schedule: BranchSchedule,
  now: number,
) {
  if (result === null) return "";
  if (result !== "wp.status.set") return tp(locale, result);
  // A re-read after the set (another tab cleared it) leaves nothing to name.
  const shown = schedule.liveStatus;
  if (shown === null) return "";
  return tp(locale, "wp.status.set", {
    status: tp(locale, labelOf(shown.status)),
    time: endTimeOf(locale, new Date(shown.expiresAt), now),
  });
}

function labelOf(status: string): ProviderCopyKey {
  return STATUS_LABELS[status] ?? "wp.status.other";
}

/** A lost answer, or one not yet given: the same change keeps its key, so a retry replays. */
function isUnanswered(outcome: BranchOutcome<unknown>): boolean {
  return (
    outcome.status === "offline" ||
    outcome.status === "unavailable" ||
    outcome.status === "rate-limited" ||
    (outcome.status === "refused" && outcome.code === IN_PROGRESS_CODE)
  );
}

function CurrentLine(props: {
  locale: Locale;
  schedule: BranchSchedule;
  line: StatusLine;
  now: number;
}) {
  const { locale } = props;
  const status = props.schedule.liveStatus;
  if (status === null) return <p>{tp(locale, "wp.status.none")}</p>;
  const label = tp(locale, labelOf(status.status));
  if (props.line === "current") {
    const time = endTimeOf(locale, new Date(status.expiresAt), props.now);
    return <p>{tp(locale, "wp.status.current", { status: label, time })}</p>;
  }
  const hours = Math.floor((props.now - Date.parse(status.setAt)) / HOUR_MS);
  return (
    <p className="trust-stale">
      {hours < 1
        ? tp(locale, "wp.status.expiredRecent", { status: label })
        : tp(locale, "wp.status.expired", { status: label, hours })}
    </p>
  );
}

function LengthChoice(props: {
  schedule: BranchSchedule;
  options: LiveStatusOptions | null;
  optionsRefusal: BranchRefusal | null;
  onRetry: () => void;
  chosen: Length | null;
  now: number;
  isDisabled: boolean;
  onChoose: (length: Length) => void;
}) {
  const { locale } = useProviderLocale();
  const pathname = usePathname();
  const { untilClosingEndsAt, isOpenNow } = props.schedule;
  const reasonId = useId();
  if (props.optionsRefusal !== null)
    return (
      <ProviderRefusalNotice
        refusal={props.optionsRefusal}
        returnTo={pathname}
        onRetry={props.onRetry}
      />
    );
  const hoursText = (hours: number) =>
    tp(locale, hours === 1 ? "wp.status.hour" : "wp.status.hours", {
      count: hours,
      time: endTimeOf(locale, endOf(props.now, hours), props.now),
    });
  const closingText =
    untilClosingEndsAt === null
      ? tp(locale, "wp.status.untilClosingLabel")
      : tp(locale, "wp.status.untilClosing", {
          time: endTimeOf(locale, new Date(untilClosingEndsAt), props.now),
        });
  const chosenText =
    props.chosen === UNTIL_CLOSING
      ? closingText
      : props.chosen === null
        ? null
        : hoursText(props.chosen);
  return (
    <details className="status-length">
      <summary>
        {tp(locale, "wp.status.duration")}
        {chosenText !== null && <strong>{chosenText}</strong>}
      </summary>
      <fieldset>
        <legend className="visually-hidden">{tp(locale, "wp.status.duration")}</legend>
        {props.options?.durationsHours.map((hours) => (
          <label key={hours}>
            <input
              type="radio"
              name="status-length"
              checked={props.chosen === hours}
              disabled={props.isDisabled}
              onChange={() => props.onChoose(hours)}
            />
            {hoursText(hours)}
          </label>
        ))}
        <label>
          <input
            type="radio"
            name="status-length"
            checked={props.chosen === UNTIL_CLOSING}
            disabled={props.isDisabled || untilClosingEndsAt === null}
            aria-describedby={untilClosingEndsAt === null ? reasonId : undefined}
            onChange={() => props.onChoose(UNTIL_CLOSING)}
          />
          {closingText}
        </label>
        {untilClosingEndsAt === null && (
          <p id={reasonId}>
            {tp(locale, isOpenNow === null ? "wp.status.noHours" : "wp.status.closedNow")}
          </p>
        )}
      </fieldset>
    </details>
  );
}
