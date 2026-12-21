import type { BranchSchedule, RegularHours } from "@/lib/branch-hours-api";

// ST-053 slice d: the schedule the hours page's tests start from: Jayanagar, open Monday 9 am to
// 6 pm and Tuesday all day, closed the rest of the week, with no holidays.

export const hours = (
  dayOfWeek: number,
  opensAt: string,
  closesAt: string,
  scheduleKind = "OPENING",
): RegularHours => ({ scheduleKind, dayOfWeek, opensAt, closesAt });

export function aSchedule(overrides: Partial<BranchSchedule> = {}): BranchSchedule {
  return {
    branchId: "branch-1",
    name: "Jayanagar",
    nameKn: null,
    version: 3,
    regularHours: [hours(1, "09:00", "18:00"), hours(2, "00:00", "24:00")],
    specialHours: [],
    liveStatus: null,
    liveStatusTag: "tag-1",
    isOpenNow: true,
    untilClosingEndsAt: null,
    ...overrides,
  };
}
