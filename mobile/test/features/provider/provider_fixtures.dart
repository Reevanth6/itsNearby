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
  BranchLiveStatus? liveStatus,
}) => BranchSummary(
  id: id,
  name: 'Indiranagar',
  nameKn: null,
  status: status,
  localityName: 'Indiranagar',
  publishBlockers: publishBlockers,
  hasHours: hasHours,
  isLocationWaiting: isLocationWaiting,
  liveStatus: liveStatus,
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
  Map<String, Object?>? liveStatus,
}) => {
  'id': id,
  'name': name,
  'nameKn': nameKn,
  'status': status,
  'localityName': localityName,
  'publishBlockers': publishBlockers,
  'hasHours': hasHours,
  'locationReview': locationReview,
  'liveStatus': liveStatus,
};

Map<String, Object?> claimJson({
  String id = 'claim-1',
  String status = 'SUBMITTED',
  String businessId = 'business-1',
}) => {
  'id': id,
  'status': status,
  'target': {'businessId': businessId},
};

const optionsJson = {
  'durationsHours': [1, 2, 4],
  'defaultHours': 2,
};
