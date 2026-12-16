import type { CaseSummary, VerificationCase } from "@/lib/verification-api";

// Test data for the verification console (ST-052 slice 3), in the shapes of API-90.1/90.2.

export const summaryItem: CaseSummary = {
  caseId: "case-1",
  claimId: "claim-1",
  queue: "STANDARD",
  status: "OPEN",
  priority: 0,
  slaDueAt: "2026-12-16T06:30:00Z",
  slaState: "ON_TRACK",
  businessName: "Sri Lakshmi Stores",
  claimType: "CLAIM_EXISTING",
  submittedAt: "2026-12-14T06:30:00Z",
  assignee: null,
  evidenceCount: 2,
  hasConflict: false,
};

export function aCase(change: (found: VerificationCase) => void = () => {}): VerificationCase {
  const found: VerificationCase = {
    case: {
      id: "case-1",
      queue: "STANDARD",
      status: "ASSIGNED",
      slaDueAt: "2026-12-16T06:30:00Z",
      slaState: "DUE_SOON",
      assignee: { id: "user-1", isMe: true },
      escalation: null,
      linkedAt: null,
    },
    claim: {
      id: "claim-1",
      claimType: "CLAIM_EXISTING",
      relationship: "OWNER",
      status: "SUBMITTED",
      note: "I run this shop.",
      submittedAt: "2026-12-14T06:30:00Z",
      decidedAt: null,
      decisionReasonCode: null,
      decisionNote: null,
      version: 3,
    },
    claimant: {
      id: "user-9",
      maskedPhone: "+91******0009",
      accountStatus: "ACTIVE",
      accountCreatedAt: "2026-11-01T06:30:00Z",
      otherClaims: [],
    },
    business: {
      id: "business-1",
      name: "Sri Lakshmi Stores",
      verificationStatus: "UNVERIFIED",
      publicationStatus: "PUBLISHED",
      managementStatus: "UNMANAGED",
      isClaimantsDraft: false,
      duplicateAcknowledgedAt: null,
    },
    evidence: [
      {
        id: "evidence-1",
        evidenceType: "GST_CERTIFICATE",
        status: "PENDING",
        hasFile: true,
        hasReference: true,
        isPurged: false,
        uploadedAt: "2026-12-14T06:00:00Z",
        geotagBand: null,
      },
      {
        id: "evidence-2",
        evidenceType: "UTILITY_BILL",
        status: "PENDING",
        hasFile: true,
        hasReference: false,
        isPurged: true,
        uploadedAt: "2026-12-14T06:00:00Z",
        geotagBand: null,
      },
    ],
    conflicts: [],
    history: {
      moves: [
        {
          from: null,
          to: "SUBMITTED",
          reasonCode: null,
          isByStaff: false,
          at: "2026-12-14T06:30:00Z",
        },
      ],
      responses: [],
      appeals: [],
      staffNotes: [],
    },
    riskSignals: [],
    linkCandidates: [],
  };
  change(found);
  return found;
}
