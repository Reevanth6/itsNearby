import type { CallGuard } from "@/lib/auth";
import {
  addSpecialHours,
  IN_PROGRESS_CODE,
  OVERLAP_CODE,
  type NewSpecialHours,
} from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { randomId } from "@/lib/random-id";

// Adding a holiday or special hours to this branch and, if chosen, to others (ST-053 slice d;
// design §36.3, §36.8 items 5 and 6; AC-d7, AC-d8; q12; architect D-A4, D-A5; security S-67, S-68,
// S-70).

/** q12: a client loop is fine up to this many branches (architect §10). */
export const MAX_OTHER_BRANCHES = 50;

/** What an add to one branch came to, as the result list says it. */
export type AddResult =
  "added" | "overlap" | "limit" | "noAccess" | "invalid" | "unreached" | "notSent" | "refused";

export type Target = { id: string; name: string };
export type AddReport = { target: Target; result: AddResult }[];

/**
 * S-68: one random key per branch per attempt, kept with the exact body sent until a definite
 * answer. A network failure, a 5xx, a 429 or a duplicate still running keeps it, so "Try again"
 * is the same request; any other answer drops it, and another body gets another key.
 */
export function specialKeys() {
  const kept = new Map<string, { body: string; key: string }>();
  return {
    keyFor(branchId: string, row: NewSpecialHours): string {
      const body = JSON.stringify(row);
      const held = kept.get(branchId);
      if (held?.body === body) return held.key;
      const key = randomId();
      kept.set(branchId, { body, key });
      return key;
    },
    settle(branchId: string, outcome: BranchOutcome<unknown>) {
      if (!isUnanswered(outcome)) kept.delete(branchId);
    },
    clear: () => kept.clear(),
  };
}

export type SpecialKeys = ReturnType<typeof specialKeys>;

function isUnanswered(outcome: BranchOutcome<unknown>): boolean {
  switch (outcome.status) {
    case "offline":
    case "unavailable":
    case "rate-limited":
      return true;
    case "refused":
      return outcome.code === IN_PROGRESS_CODE;
    default:
      return false;
  }
}

/** S-67: a 409 by its code; only an overlap is "already has". */
export function addResultOf(outcome: BranchOutcome<unknown>): AddResult {
  switch (outcome.status) {
    case "found":
      return "added";
    case "not-found":
      return "noAccess";
    case "invalid":
      return "invalid";
    case "offline":
    case "unavailable":
      return "unreached";
    case "rate-limited":
    case "signed-out":
      return "notSent";
    case "refused":
      return refusalResultOf(outcome.code);
    default:
      return "refused";
  }
}

function refusalResultOf(code: string): AddResult {
  if (code === OVERLAP_CODE) return "overlap";
  if (code === "special_hours_limit_reached") return "limit";
  return code === IN_PROGRESS_CODE ? "unreached" : "refused";
}

/** Worth "Try again": the rest would be refused the same way (AC-d7: an overlap may be gone). */
export function isRetryable(result: AddResult): boolean {
  return result === "unreached" || result === "notSent" || result === "overlap";
}

/** A refusal of this branch that would refuse every branch alike (the same row and note). */
const STOPS_THE_REST: readonly AddResult[] = ["invalid", "refused", "noAccess"];

/**
 * S-70: the targets one at a time, under one guard, checked before each send. The current branch
 * goes first, and when it is refused for the row itself nothing more is sent. A 429 or a sign-out
 * stops the loop; what wasn't sent is reported so.
 */
export async function addToBranches(
  targets: readonly Target[],
  row: NewSpecialHours,
  keys: SpecialKeys,
  guard: CallGuard,
): Promise<{ report: AddReport; first: BranchOutcome<unknown> | null }> {
  const report: AddReport = [];
  let first: BranchOutcome<unknown> | null = null;
  let isStopped = false;
  for (const [index, target] of targets.entries()) {
    if (isStopped || guard.signal.aborted) {
      report.push({ target, result: "notSent" });
      continue;
    }
    const outcome = await addSpecialHours(target.id, row, keys.keyFor(target.id, row), guard);
    keys.settle(target.id, outcome);
    const result = addResultOf(outcome);
    report.push({ target, result });
    if (index === 0) first = outcome;
    isStopped =
      outcome.status === "rate-limited" ||
      outcome.status === "signed-out" ||
      (index === 0 && STOPS_THE_REST.includes(result));
  }
  return { report, first };
}

/** S-70: other branches only from 40.6b's answer for this business, without this one, deduped. */
export function otherTargets(branches: readonly Target[], currentId: string): Target[] {
  const seen = new Set([currentId]);
  const targets: Target[] = [];
  for (const branch of branches) {
    if (seen.has(branch.id)) continue;
    seen.add(branch.id);
    targets.push(branch);
  }
  return targets.slice(0, MAX_OTHER_BRANCHES);
}
