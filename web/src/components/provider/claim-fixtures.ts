import type { Claim, ClaimEvidence, ClaimSummary } from "@/lib/claims-api";

// Claims as the API sends them (ST-053 slice f), for the tests.

export const DOCUMENT_TYPES = [
  "GST_CERTIFICATE",
  "SHOP_ESTABLISHMENT_LICENSE",
  "UTILITY_BILL",
  "TRADE_LICENSE",
  "UDYAM_REGISTRATION",
];

export function anEvidence(overrides: Partial<ClaimEvidence> = {}): ClaimEvidence {
  return {
    id: "evidence-1",
    evidenceType: "UTILITY_BILL",
    status: "SUBMITTED",
    hasReference: false,
    createdAt: "2026-12-18T05:30:00Z",
    ...overrides,
  };
}

export function aClaim(overrides: Partial<Claim> = {}): Claim {
  return {
    id: "claim-1",
    status: "DRAFT",
    claimType: "CLAIM_EXISTING",
    relationship: "OWNER",
    target: { businessId: "business-1", name: "Lakshmi Stores" },
    requiredEvidence: [
      { kind: "DOCUMENT", anyOf: DOCUMENT_TYPES },
      { kind: "PRESENCE", anyOf: ["STOREFRONT_PHOTO"] },
    ],
    evidence: [],
    decisionReasonCode: null,
    decisionNote: null,
    infoRequested: null,
    appealable: false,
    submitBy: null,
    respondBy: null,
    appealBy: null,
    appealClosedReason: null,
    history: [{ status: "DRAFT", at: "2026-12-18T05:00:00Z" }],
    createdAt: "2026-12-18T05:00:00Z",
    ...overrides,
  };
}

export function aClaimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    id: "claim-1",
    status: "DRAFT",
    claimType: "CLAIM_EXISTING",
    target: { businessId: "business-1", name: "Lakshmi Stores" },
    createdAt: "2026-12-18T05:00:00Z",
    appealable: false,
    hasMessage: false,
    ...overrides,
  };
}
