import type { VerificationCase } from "@/lib/verification-api";

// Which files an appeal sent (ST-093 design §4.5, API-90.2). A claim can be appealed more than once
// (upheld, rejected again, appealed again): each file is marked with the appeal that named it, and
// only the open appeal's are new for the reviewer deciding it.

export type AppealMark = { isOpen: boolean; at: string };

type Appeal = VerificationCase["history"]["appeals"][number];

/** File id to the appeal that sent it. Ids that aren't strings are skipped (the answer is cast). */
export function appealMarksOf(appeals: readonly Appeal[]): ReadonlyMap<string, AppealMark> {
  const marks = new Map<string, AppealMark>();
  for (const appeal of appeals) {
    const ids = Array.isArray(appeal.evidenceIds) ? appeal.evidenceIds : [];
    for (const id of ids) {
      if (typeof id === "string")
        marks.set(id, { isOpen: appeal.status === "OPEN", at: appeal.at });
    }
  }
  return marks;
}
