import type { LiveStatus } from "@/lib/branch-hours-api";
import { randomId } from "@/lib/random-id";

// The live-status page's rules (ST-053 slice d; design §36.4; AC-d9 to AC-d13; UX M7, N11, q7).

const HOUR_MS = 3_600_000;
const MANAGED = "MANAGED";
const ACTIVE = "ACTIVE";
const PUBLISHED = "PUBLISHED";
const SUSPENDED = "SUSPENDED";

/** What the current line says: a status still current, none, or one that has run out (INV-06). */
export type StatusLine = "current" | "none" | "expired";

/**
 * M7: current only while the server said so and its end hasn't passed. The end is the clock's
 * (`expiryAt`, D-A8: after a set, the answer's arrival plus its length) or else `expiresAt`.
 */
export function statusLineOf(
  status: LiveStatus | null,
  now: number,
  expiryAt?: number,
): StatusLine {
  if (status === null) return "none";
  const end = expiryAt ?? Date.parse(status.expiresAt);
  return status.isCurrent && end > now ? "current" : "expired";
}

/** q7: each duration's end on this clock, an estimate; the server's `expiresAt` is what it is. */
export function endOf(now: number, durationHours: number): Date {
  return new Date(now + durationHours * HOUR_MS);
}

/** Why the status can't be set now, as a copy key; null when it can (N11, AC-d12, AC-d13). */
export type BlockReason =
  | "wp.suspended.liveStatus"
  | "wp.status.blocked.unmanaged"
  | "wp.status.blocked.closed"
  | "wp.status.blocked.notPublished"
  | "wp.status.blocked.offline";

export function blockReasonOf(facts: {
  managementStatus: string;
  operationalStatus: string;
  branchStatus: string | null;
  isOnline: boolean;
}): BlockReason | null {
  // J04: said before what else would refuse it, as the API does (ST-081 design §4.1).
  if (facts.operationalStatus === SUSPENDED || facts.branchStatus === SUSPENDED)
    return "wp.suspended.liveStatus";
  // LiveStatusService: a status nobody would see is refused (D037, architect F14).
  if (facts.managementStatus !== MANAGED) return "wp.status.blocked.unmanaged";
  if (facts.operationalStatus !== ACTIVE) return "wp.status.blocked.closed";
  // N11: a draft or hidden branch shows customers nothing; null while the list is still read.
  if (facts.branchStatus !== null && facts.branchStatus !== PUBLISHED)
    return "wp.status.blocked.notPublished";
  return facts.isOnline ? null : "wp.status.blocked.offline";
}

/**
 * One Idempotency-Key per change asked for at a tag, kept until an answer: a retry after a lost
 * answer is the same change, replayed; another change, or the same after a new tag, a new key.
 */
export function statusKeyKeeper(): {
  keyFor: (tag: string, change: string) => string;
  forget: () => void;
} {
  let kept: { name: string; key: string } | null = null;
  return {
    keyFor: (tag, change) => {
      const name = `${tag}|${change}`;
      if (kept?.name !== name) kept = { name, key: randomId() };
      return kept.key;
    },
    forget: () => {
      kept = null;
    },
  };
}
