import type { GrievanceSummary, StaffGrievance } from "@/lib/grievance-admin-api";

// Test data for the grievance console (ST-080 slice 3b).

export function aSummary(overrides: Partial<GrievanceSummary> = {}): GrievanceSummary {
  return {
    id: "grievance-1",
    ticketNumber: "GRV-2026-000001",
    category: "CONTENT",
    status: "RECEIVED",
    createdAt: "2026-12-15T04:30:00Z",
    acknowledgeBy: "2026-12-16T04:30:00Z",
    resolveBy: "2027-01-14T04:30:00Z",
    acknowledgeSla: "ON_TRACK",
    resolveSla: "ON_TRACK",
    assignedTo: null,
    version: 3,
    ...overrides,
  };
}

export function aGrievance(
  overrides: Partial<StaffGrievance> = {},
  summary: Partial<GrievanceSummary> = {},
): StaffGrievance {
  return {
    summary: aSummary(summary),
    targetType: "BUSINESS",
    targetId: "business-9",
    description: "The listing shows my home address.",
    maskedEmail: "a***@example.com",
    maskedPhone: "+91******0001",
    isRaisedBySignedInUser: false,
    reasonCode: null,
    outcomeNote: null,
    linkedModerationCaseId: null,
    isPersonalDataRemoved: false,
    history: [
      { fromStatus: null, toStatus: "RECEIVED", actorUserId: null, at: "2026-12-15T04:30:00Z" },
    ],
    ...overrides,
  };
}
