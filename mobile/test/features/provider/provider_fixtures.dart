import 'dart:convert';

import 'package:itsnearby/core/provider/live_status_queue.dart';
import 'package:itsnearby/core/provider/provider_models.dart';

// Provider-mode test data (ST-054 m1): the models, and the API's JSON for the same things.

MyBusiness business({
  String id = 'business-1',
  String verificationStatus = 'VERIFIED',
  String operationalStatus = 'ACTIVE',
  Set<BusinessRole> roles = const {BusinessRole.owner},
}) => MyBusiness(
  id: id,
  name: 'Ravi Stores',
  nameKn: null,
  roles: roles,
  verificationStatus: verificationStatus,
  publicationStatus: 'PUBLISHED',
  operationalStatus: operationalStatus,
  branchCount: 1,
);

ClaimSummary claim({
  String id = 'claim-1',
  String status = 'SUBMITTED',
  String businessId = 'business-1',
}) => ClaimSummary(id: id, status: status, businessId: businessId);

BranchLiveStatus live({
  required DateTime expiresAt,
  String status = 'BUSY',
  bool isCurrent = true,
}) => BranchLiveStatus(status: status, expiresAt: expiresAt, isCurrent: isCurrent);

BranchSummary branch({
  String id = 'branch-1',
  String status = 'PUBLISHED',
  List<String> publishBlockers = const [],
  bool hasHours = true,
  bool isLocationWaiting = false,
  bool isLocationApproximate = false,
  BranchLiveStatus? liveStatus,
  String liveStatusTag = 'none',
}) => BranchSummary(
  id: id,
  name: 'Indiranagar',
  nameKn: null,
  status: status,
  localityName: 'Indiranagar',
  publishBlockers: publishBlockers,
  hasHours: hasHours,
  isLocationWaiting: isLocationWaiting,
  isLocationApproximate: isLocationApproximate,
  liveStatus: liveStatus,
  liveStatusTag: liveStatusTag,
);

Map<String, Object?> businessJson({
  String id = 'business-1',
  String name = 'Ravi Stores',
  String? nameKn,
  List<String> roles = const ['OWNER'],
  String verificationStatus = 'VERIFIED',
  String operationalStatus = 'ACTIVE',
}) => {
  'id': id,
  'name': name,
  'nameKn': nameKn,
  'roles': roles,
  'verificationStatus': verificationStatus,
  'publicationStatus': 'PUBLISHED',
  'operationalStatus': operationalStatus,
  'branchCount': 1,
};

Map<String, Object?> branchJson({
  String id = 'branch-1',
  String name = 'Indiranagar',
  String? nameKn,
  String status = 'PUBLISHED',
  String? localityName = 'Indiranagar',
  List<String> publishBlockers = const [],
  bool hasHours = true,
  Object? locationReview,
  bool? isLocationApproximate = false,
  Map<String, Object?>? liveStatus,
  String liveStatusTag = 'none',
}) => {
  'id': id,
  'name': name,
  'nameKn': nameKn,
  'status': status,
  'localityName': localityName,
  'publishBlockers': publishBlockers,
  'hasHours': hasHours,
  'locationReview': locationReview,
  'isLocationApproximate': ?isLocationApproximate,
  'liveStatus': liveStatus,
  'liveStatusTag': liveStatusTag,
};

Map<String, Object?> claimJson({
  String id = 'claim-1',
  String status = 'SUBMITTED',
  String businessId = 'business-1',
  bool? hasMessage = false,
}) => {
  'id': id,
  'status': status,
  'target': {'businessId': businessId},
  'hasMessage': ?hasMessage,
};

const optionsJson = {
  // What the API ships with (DEC-072 item 1).
  'durationsHours': [1, 2, 4, 8, 12, 24],
  'defaultHours': 4,
  'maxHours': 24,
  'isUntilClosingOffered': true,
  'queuedChangeAskAfterMinutes': 15,
};

/// The schedule read (design §9.2 item 4) of an open branch, unless told otherwise.
Map<String, Object?> scheduleJson({
  String branchId = 'branch-1',
  String name = 'Indiranagar',
  String? nameKn,
  Map<String, Object?>? liveStatus,
  String liveStatusTag = 'none',
  bool? isOpenNow = true,
  String? untilClosingEndsAt = '2026-12-20T15:30:00Z',
  int version = 3,
  List<Map<String, Object>> regularHours = const [],
  List<Map<String, Object?>> specialHours = const [],
}) => {
  'branchId': branchId,
  'name': name,
  'nameKn': nameKn,
  'version': version,
  'regularHours': regularHours,
  'specialHours': specialHours,
  'liveStatus': liveStatus,
  'liveStatusTag': liveStatusTag,
  'isOpenNow': isOpenNow,
  'untilClosingEndsAt': untilClosingEndsAt,
};

/// A special-hours row as API-40.7 lists it; closed all day unless [kind] says otherwise.
Map<String, Object?> specialJson(
  String id,
  String dateFrom, {
  String? dateTo,
  String kind = 'CLOSED',
  String? opensAt,
  String? closesAt,
  String? note,
}) => {
  'id': id,
  'dateFrom': dateFrom,
  'dateTo': dateTo ?? dateFrom,
  'kind': kind,
  'opensAt': opensAt,
  'closesAt': closesAt,
  'note': note,
};

/// A change queued offline (design §9.3) for branch-1, tapped at [queuedAt].
QueuedLiveStatus queuedChange({
  String branchId = 'branch-1',
  String status = 'BUSY',
  int durationHours = 2,
  String idempotencyKey = 'key-1',
  String liveStatusTag = 'none',
  DateTime? queuedAt,
  int askAfterMinutes = 15,
  DateTime? notBefore,
}) => QueuedLiveStatus(
  branchId: branchId,
  status: status,
  durationHours: durationHours,
  idempotencyKey: idempotencyKey,
  liveStatusTag: liveStatusTag,
  queuedAt: queuedAt ?? DateTime.utc(2026, 12, 20, 6, 30),
  askAfterMinutes: askAfterMinutes,
  notBefore: notBefore,
);

/// The queue as the store writes it, for [userId].
String storedQueue(List<QueuedLiveStatus> entries, {String userId = 'user-1'}) => jsonEncode({
  'v': 1,
  'userId': userId,
  'entries': [for (final entry in entries) entry.toJson()],
});

/// One weekly interval as API-40.10 sends and takes it.
Map<String, Object> intervalJson(
  int dayOfWeek,
  String opensAt,
  String closesAt, {
  String kind = 'OPENING',
}) => {'scheduleKind': kind, 'dayOfWeek': dayOfWeek, 'opensAt': opensAt, 'closesAt': closesAt};

/// API-40.21's claim read (SCR-MP-03), a claim of an existing listing in review unless told
/// otherwise. [history] is oldest first, as the API sends it.
Map<String, Object?> claimDetailJson({
  String id = 'claim-1',
  String status = 'IN_REVIEW',
  String claimType = 'CLAIM_EXISTING',
  String relationship = 'OWNER',
  List<Map<String, Object?>> evidence = const [],
  List<Map<String, Object?>>? history,
  String? decisionReasonCode,
  String? decisionNote,
  String? infoRequested,
  bool isAppealable = false,
  String? submitBy,
  String? respondBy,
  String? appealBy,
  String? appealClosedReason,
  List<String> photos = const ['STOREFRONT_PHOTO'],
}) => {
  'id': id,
  'status': status,
  'claimType': claimType,
  'relationship': relationship,
  'target': {'businessId': 'business-1', 'name': 'Ravi Stores'},
  'requiredEvidence': [
    {
      'kind': 'DOCUMENT',
      'anyOf': ['GST_CERTIFICATE', 'SHOP_ESTABLISHMENT_LICENSE', 'UTILITY_BILL'],
    },
    {'kind': 'PRESENCE', 'anyOf': photos},
  ],
  'evidence': evidence,
  'decisionReasonCode': decisionReasonCode,
  'decisionNote': decisionNote,
  'infoRequested': infoRequested,
  'appealable': isAppealable,
  'submitBy': submitBy,
  'respondBy': respondBy,
  'appealBy': appealBy,
  'appealClosedReason': appealClosedReason,
  'history':
      history ??
      [
        {'status': 'SUBMITTED', 'at': '2026-12-18T04:30:00Z'},
        {'status': status, 'at': '2026-12-19T11:33:00Z'},
      ],
  'createdAt': '2026-12-18T04:00:00Z',
};

Map<String, Object?> evidenceJson({
  String id = 'evidence-1',
  String evidenceType = 'GST_CERTIFICATE',
  String status = 'SUBMITTED',
  bool hasReference = false,
  String createdAt = '2026-12-18T04:10:00Z',
  String? deletedReason,
}) => {
  'id': id,
  'evidenceType': evidenceType,
  'status': status,
  'hasReference': hasReference,
  'createdAt': createdAt,
  'deletedReason': ?deletedReason,
};
