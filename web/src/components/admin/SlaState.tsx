import type { Tone } from "@/lib/result-text";

/** How urgent each state is, in colour beside its words (UX-DS-01, AD-02). */
const TONES: Partial<Record<string, Tone>> = {
  ON_TRACK: "good",
  MET: "good",
  DUE_SOON: "careful",
  BREACHED: "bad",
};

/** "On track", "Due soon" or "Overdue"; a state this page doesn't know has no colour. */
export function SlaState({ state, label }: { state: string; label: string }) {
  return <span className={`state ${TONES[state] ?? "plain"}`}>{label}</span>;
}
