/// API-40.21's claim as SCR-MP-03 reads it (ST-054 m3), an allowlist like every provider model
/// (security ST-054 S-4); `provider_models.dart` exports it.
library;

/// API-40.21's item as SCR-MP-03 shows it (ST-054 m3): an allowlist of what the claimant may
/// see (S-4). Each evidence's type and status, never its file or reference; the reviewer is never
/// named.
class ProviderClaim {
  const ProviderClaim({
    required this.id,
    required this.status,
    required this.claimType,
    required this.relationship,
    required this.businessId,
    required this.businessName,
    required this.evidence,
    required this.history,
    this.decisionReasonCode,
    this.decisionNote,
    this.infoRequested,
    required this.isAppealable,
    this.respondBy,
    this.appealBy,
    this.appealClosedReason,
  });

  factory ProviderClaim.fromJson(Map<String, dynamic> json) {
    final target = json['target'] as Map<String, dynamic>;
    return ProviderClaim(
      id: json['id'] as String,
      status: json['status'] as String,
      claimType: json['claimType'] as String,
      relationship: json['relationship'] as String,
      businessId: target['businessId'] as String,
      businessName: target['name'] as String,
      evidence: [
        for (final item in json['evidence'] as List<dynamic>)
          ClaimEvidence.fromJson(item as Map<String, dynamic>),
      ],
      history: [
        for (final item in json['history'] as List<dynamic>)
          ClaimStep.fromJson(item as Map<String, dynamic>),
      ],
      decisionReasonCode: json['decisionReasonCode'] as String?,
      decisionNote: json['decisionNote'] as String?,
      infoRequested: json['infoRequested'] as String?,
      isAppealable: json['appealable'] as bool,
      respondBy: _instantOf(json['respondBy']),
      appealBy: _instantOf(json['appealBy']),
      appealClosedReason: json['appealClosedReason'] as String?,
    );
  }

  final String id;

  /// SM-02's status, as the claims list's.
  final String status;

  /// CLAIM_EXISTING, NEW_BUSINESS_VERIFICATION or RECLAIM_UNMANAGED.
  final String claimType;

  /// OWNER or AUTHORIZED_REPRESENTATIVE.
  final String relationship;
  final String businessId;
  final String businessName;
  final List<ClaimEvidence> evidence;

  /// The statuses the claim reached, oldest first.
  final List<ClaimStep> history;

  /// Why it was rejected, or what an information request asks for.
  final String? decisionReasonCode;

  /// The reviewer's note to the claimant on a rejection (PROV-03.1).
  final String? decisionNote;

  /// The reviewer's note with an information request.
  final String? infoRequested;

  /// Whether the API would take an appeal now (PROV-03.2); it decides again.
  final bool isAppealable;
  final DateTime? respondBy;
  final DateTime? appealBy;

  /// Why a rejection can't be appealed: APPEALED, BUSINESS_VERIFIED or WINDOW_PASSED.
  final String? appealClosedReason;
}

/// One evidence item as the claimant sees it: its type and the review's status, never the file.
class ClaimEvidence {
  const ClaimEvidence({
    required this.id,
    required this.evidenceType,
    required this.status,
    required this.hasReference,
  });

  factory ClaimEvidence.fromJson(Map<String, dynamic> json) => ClaimEvidence(
    id: json['id'] as String,
    evidenceType: json['evidenceType'] as String,
    status: json['status'] as String,
    hasReference: json['hasReference'] as bool,
  );

  final String id;
  final String evidenceType;

  /// SUBMITTED, ACCEPTED, INSUFFICIENT or REJECTED.
  final String status;

  /// A GSTIN was given with it; the GSTIN itself is never read back.
  final bool hasReference;
}

/// A status a claim reached, and when (API-40.21 `history[]`).
class ClaimStep {
  const ClaimStep({required this.status, required this.at});

  factory ClaimStep.fromJson(Map<String, dynamic> json) =>
      ClaimStep(status: json['status'] as String, at: DateTime.parse(json['at'] as String));

  final String status;
  final DateTime at;
}

DateTime? _instantOf(Object? value) => switch (value) {
  null => null,
  final Object instant => DateTime.parse(instant as String),
};
