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
    required this.requiredEvidence,
    required this.evidence,
    required this.history,
    this.decisionReasonCode,
    this.decisionNote,
    this.infoRequested,
    required this.isAppealable,
    this.submitBy,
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
      requiredEvidence: [
        for (final group in json['requiredEvidence'] as List<dynamic>)
          RequiredEvidence.fromJson(group as Map<String, dynamic>),
      ],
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
      submitBy: _instantOf(json['submitBy']),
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

  /// The kinds of evidence a submission needs, each met by any one of its types, in the API's
  /// order: the documents, then the storefront photo.
  final List<RequiredEvidence> requiredEvidence;
  final List<ClaimEvidence> evidence;

  /// The statuses the claim reached, oldest first.
  final List<ClaimStep> history;

  /// Why it was rejected, or what an information request asks for.
  final String? decisionReasonCode;

  /// The reviewer's note to the claimant with an approval, a rejection or an upheld appeal, while
  /// that decision stands (PROV-03.1, BUG-045).
  final String? decisionNote;

  /// The reviewer's note with an information request.
  final String? infoRequested;

  /// Whether the API would take an appeal now (PROV-03.2); it decides again.
  final bool isAppealable;

  /// While a draft: it is closed after this, its files and note deleted (DEC-099).
  final DateTime? submitBy;
  final DateTime? respondBy;
  final DateTime? appealBy;

  /// Why a rejection can't be appealed: APPEALED, BUSINESS_VERIFIED or WINDOW_PASSED.
  final String? appealClosedReason;

  /// The evidence types a file may be attached as: the documents, then the photo (UX U33).
  List<String> get attachableTypes => [for (final group in requiredEvidence) ...group.anyOf];

  /// Whether files can be added now (API-40.19): for a reply, or for an appeal not yet sent
  /// (ST-093, DEC-066). A draft's files are added on the web.
  bool get takesFiles => status == 'INFO_REQUESTED' || (status == 'REJECTED' && isAppealable);

  /// The files of the reply or the appeal being written: those added since the latest information
  /// request, or since the rejection (`EvidenceRules.RoundStartedAtSql`; the web's `roundFiles`).
  /// They are what it sends, what its "n of 5" counts and what can be removed. Empty when the
  /// claim takes no files.
  List<String> get newFiles {
    if (!takesFiles) return const [];
    final reachedAt = [
      for (final step in history)
        if (step.status == status) step.at,
    ];
    if (reachedAt.isEmpty) return const [];
    final latest = reachedAt.reduce((last, at) => at.isAfter(last) ? at : last);
    return [
      for (final item in evidence)
        if (!item.isDeleted && item.createdAt.isAfter(latest)) item.id,
    ];
  }
}

/// One kind of evidence a submission needs (API-40.21 `requiredEvidence[]`): any one of [anyOf].
class RequiredEvidence {
  const RequiredEvidence({required this.kind, required this.anyOf});

  factory RequiredEvidence.fromJson(Map<String, dynamic> json) => RequiredEvidence(
    kind: json['kind'] as String,
    anyOf: [for (final type in json['anyOf'] as List<dynamic>) type as String],
  );

  /// DOCUMENT or PRESENCE.
  final String kind;
  final List<String> anyOf;
}

/// One evidence item as the claimant sees it: its type and the review's status, never the file.
class ClaimEvidence {
  const ClaimEvidence({
    required this.id,
    required this.evidenceType,
    required this.status,
    required this.hasReference,
    required this.createdAt,
    this.deletedReason,
  });

  factory ClaimEvidence.fromJson(Map<String, dynamic> json) => ClaimEvidence(
    id: json['id'] as String,
    evidenceType: json['evidenceType'] as String,
    status: json['status'] as String,
    hasReference: json['hasReference'] as bool,
    createdAt: DateTime.parse(json['createdAt'] as String),
    deletedReason: json['deletedReason'] as String?,
  );

  final String id;
  final String evidenceType;

  /// SUBMITTED, ACCEPTED, INSUFFICIENT or REJECTED.
  final String status;

  /// A GSTIN was given with it; the GSTIN itself is never read back.
  final bool hasReference;

  /// When it was attached: a reply or an appeal sends those attached since its round began.
  final DateTime createdAt;

  /// Why our staff deleted the file (DEC-128), or null while it is kept.
  final String? deletedReason;

  /// A deleted file counts for nothing: it is in no reply or appeal, and can't be removed.
  bool get isDeleted => deletedReason != null;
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
