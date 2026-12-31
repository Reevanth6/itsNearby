/// The provider answers provider mode reads (ST-054 m1). Each model is an allowlist (security
/// ST-054 S-4): it reads only the fields it names, so a field the API adds later (an address, a
/// point) never reaches a screen by accident. An answer that lacks a named field, or has it of
/// another type, fails to read (`readAnswer` turns that into an `ApiProblem`).
library;

export 'claim_models.dart';

/// A role a caller holds on a business (API-40.1 `roles`, ARC-07.7). Unknown roles are dropped:
/// they grant nothing the phone knows how to show.
enum BusinessRole { owner, branchManager, catalogEditor }

BusinessRole? _roleOf(String role) => switch (role) {
  'OWNER' => BusinessRole.owner,
  'BRANCH_MANAGER' => BusinessRole.branchManager,
  'CATALOG_EDITOR' => BusinessRole.catalogEditor,
  _ => null,
};

/// API-40.1: a business the caller holds a role on or created as a draft (`DRAFT_CREATOR`, which
/// gives no [BusinessRole]).
class MyBusiness {
  const MyBusiness({
    required this.id,
    required this.name,
    required this.nameKn,
    required this.roles,
    required this.verificationStatus,
    required this.publicationStatus,
    required this.operationalStatus,
    required this.branchCount,
  });

  factory MyBusiness.fromJson(Map<String, dynamic> json) => MyBusiness(
    id: json['id'] as String,
    name: json['name'] as String,
    nameKn: json['nameKn'] as String?,
    roles: {for (final role in (json['roles'] as List<dynamic>).cast<String>()) ?_roleOf(role)},
    verificationStatus: json['verificationStatus'] as String,
    publicationStatus: json['publicationStatus'] as String,
    operationalStatus: json['operationalStatus'] as String,
    branchCount: json['branchCount'] as int,
  );

  final String id;
  final String name;
  final String? nameKn;
  final Set<BusinessRole> roles;

  /// SM-03: UNVERIFIED, PENDING, VERIFIED, REJECTED or REVOKED; another value is shown as sent.
  final String verificationStatus;

  /// DRAFT, PUBLISHED or HIDDEN.
  final String publicationStatus;

  /// ACTIVE, TEMPORARILY_CLOSED, PERMANENTLY_CLOSED or SUSPENDED.
  final String operationalStatus;
  final int branchCount;

  bool get isOwner => roles.contains(BusinessRole.owner);

  /// A catalog editor and nothing more: Today has nothing for them to manage (UX SCR-MP-01).
  bool get isCatalogEditorOnly =>
      roles.isNotEmpty && roles.every((role) => role == BusinessRole.catalogEditor);

  /// The role the shell names (AC-m1.3): the strongest one held, or null for a draft's creator.
  BusinessRole? get mainRole => BusinessRole.values.where(roles.contains).firstOrNull;

  /// The name in the screen's language, the English one as the fallback.
  String nameIn(String languageCode) => languageCode == 'kn' ? nameKn ?? name : name;
}

/// API-40.6b's last live status of a branch; current until it expires (INV-06).
class BranchLiveStatus {
  const BranchLiveStatus({required this.status, required this.expiresAt, required this.isCurrent});

  factory BranchLiveStatus.fromJson(Map<String, dynamic> json) => BranchLiveStatus(
    status: json['status'] as String,
    expiresAt: DateTime.parse(json['expiresAt'] as String),
    isCurrent: json['isCurrent'] as bool,
  );

  final String status;
  final DateTime expiresAt;

  /// As the server read it; the screen also treats it as ended once [expiresAt] passes.
  final bool isCurrent;
}

/// API-40.6b: a branch the caller may see in a business, with what its overview needs.
class BranchSummary {
  const BranchSummary({
    required this.id,
    required this.name,
    required this.nameKn,
    required this.status,
    required this.localityName,
    required this.publishBlockers,
    required this.hasHours,
    required this.isLocationWaiting,
    required this.isLocationApproximate,
    required this.liveStatus,
    required this.liveStatusTag,
  });

  factory BranchSummary.fromJson(Map<String, dynamic> json) => BranchSummary(
    id: json['id'] as String,
    name: json['name'] as String,
    nameKn: json['nameKn'] as String?,
    status: json['status'] as String,
    localityName: json['localityName'] as String?,
    publishBlockers: (json['publishBlockers'] as List<dynamic>).cast<String>(),
    hasHours: json['hasHours'] as bool,
    // Only whether staff are checking the location; the reason is staff's (ST-053 S-1).
    isLocationWaiting: json['locationReview'] != null,
    // Missing from the API of the release before (ST-119 slice 5).
    isLocationApproximate: json['isLocationApproximate'] == true,
    liveStatus: switch (json['liveStatus']) {
      null => null,
      final Object live => BranchLiveStatus.fromJson(live as Map<String, dynamic>),
    },
    liveStatusTag: json['liveStatusTag'] as String,
  );

  final String id;
  final String name;
  final String? nameKn;

  /// DRAFT, PUBLISHED, HIDDEN or SUSPENDED.
  final String status;

  /// Whether its owner can still publish it: not a published branch, nor one that staff suspended.
  bool get isPublishable => status == 'DRAFT' || status == 'HIDDEN';

  /// In the screen's language (API-40.6b `lang`); null for a branch with no locality yet.
  final String? localityName;
  final List<String> publishBlockers;
  final bool hasHours;
  final bool isLocationWaiting;

  /// Its place came from the typed address, not from GPS at the shop (ADR-13 safeguard 3).
  final bool isLocationApproximate;
  final BranchLiveStatus? liveStatus;

  /// The tag of the status as read (design §9.2 item 2): a change queued over it sends it as
  /// `If-Match`, so it is refused if the status changed meanwhile. Compared, never parsed.
  final String liveStatusTag;

  String nameIn(String languageCode) => languageCode == 'kn' ? nameKn ?? name : name;
}

/// `GET /v1/provider/branches/{id}/schedule` (design §9.2 item 4), the part SCR-MP-04's live
/// status reads: no address and no point (security S-4). The hours are m2b's.
class BranchSchedule {
  const BranchSchedule({
    required this.branchId,
    required this.name,
    required this.nameKn,
    required this.version,
    required this.regularHours,
    required this.specialHours,
    required this.liveStatus,
    required this.liveStatusTag,
    required this.isOpenNow,
    required this.untilClosingEndsAt,
  });

  factory BranchSchedule.fromJson(Map<String, dynamic> json) => BranchSchedule(
    branchId: json['branchId'] as String,
    name: json['name'] as String,
    nameKn: json['nameKn'] as String?,
    version: json['version'] as int,
    regularHours: [
      for (final interval in json['regularHours'] as List<dynamic>)
        WeeklyInterval.fromJson(interval as Map<String, dynamic>),
    ],
    specialHours: [
      for (final row in json['specialHours'] as List<dynamic>)
        ProviderSpecialHours.fromJson(row as Map<String, dynamic>),
    ],
    liveStatus: switch (json['liveStatus']) {
      null => null,
      final Object live => BranchLiveStatus.fromJson(live as Map<String, dynamic>),
    },
    liveStatusTag: json['liveStatusTag'] as String,
    isOpenNow: json['isOpenNow'] as bool?,
    untilClosingEndsAt: switch (json['untilClosingEndsAt']) {
      null => null,
      final Object time => DateTime.parse(time as String),
    },
  );

  final String branchId;
  final String name;
  final String? nameKn;

  /// The branch's version: a save of [regularHours] sends it as `If-Match` (API-40.10), so a
  /// change made elsewhere since this read answers 412.
  final int version;

  /// Every kind's weekly intervals, as API-40.10 replaces them.
  final List<WeeklyInterval> regularHours;

  /// The holidays and special hours from today on (Asia/Kolkata), as API-40.7 lists them.
  final List<ProviderSpecialHours> specialHours;
  final BranchLiveStatus? liveStatus;
  final String liveStatusTag;

  /// Null when the branch has no hours.
  final bool? isOpenNow;

  /// When "Until closing" would end, as a set would store it; null when it can't be chosen.
  final DateTime? untilClosingEndsAt;

  String nameIn(String languageCode) => languageCode == 'kn' ? nameKn ?? name : name;
}

/// A special-hours row of a branch (API-40.11): dates "YYYY-MM-DD", both ends included, in
/// Asia/Kolkata; times "HH:mm" for any kind but CLOSED, "24:00" as a close only.
class SpecialHoursEntry {
  const SpecialHoursEntry({
    required this.dateFrom,
    required this.dateTo,
    required this.kind,
    this.opensAt,
    this.closesAt,
    this.note,
  });

  /// CLOSED, SPECIAL_HOURS or EMERGENCY_ONLY.
  final String kind;
  final String dateFrom;
  final String dateTo;
  final String? opensAt;
  final String? closesAt;
  final String? note;

  /// API-40.11's POST body.
  Map<String, Object> toJson() => {
    'dateFrom': dateFrom,
    'dateTo': dateTo,
    'kind': kind,
    'opensAt': ?opensAt,
    'closesAt': ?closesAt,
    'note': ?note,
  };

  @override
  bool operator ==(Object other) =>
      other is SpecialHoursEntry &&
      other.dateFrom == dateFrom &&
      other.dateTo == dateTo &&
      other.kind == kind &&
      other.opensAt == opensAt &&
      other.closesAt == closesAt &&
      other.note == note;

  @override
  int get hashCode => Object.hash(dateFrom, dateTo, kind, opensAt, closesAt, note);
}

/// A saved special-hours row, with the id its delete names (API-40.11).
class ProviderSpecialHours {
  const ProviderSpecialHours({required this.id, required this.entry});

  factory ProviderSpecialHours.fromJson(Map<String, dynamic> json) => ProviderSpecialHours(
    id: json['id'] as String,
    entry: SpecialHoursEntry(
      dateFrom: json['dateFrom'] as String,
      dateTo: json['dateTo'] as String,
      kind: json['kind'] as String,
      opensAt: json['opensAt'] as String?,
      closesAt: json['closesAt'] as String?,
      note: json['note'] as String?,
    ),
  );

  final String id;
  final SpecialHoursEntry entry;
}

/// One weekly interval of a branch (API-40.10): an ISO day (1 = Monday) and "HH:mm" times in
/// Asia/Kolkata, "24:00" as a close only; a close before the open runs into the next day.
class WeeklyInterval {
  const WeeklyInterval({
    required this.scheduleKind,
    required this.dayOfWeek,
    required this.opensAt,
    required this.closesAt,
  });

  factory WeeklyInterval.fromJson(Map<String, dynamic> json) => WeeklyInterval(
    scheduleKind: json['scheduleKind'] as String,
    dayOfWeek: json['dayOfWeek'] as int,
    opensAt: json['opensAt'] as String,
    closesAt: json['closesAt'] as String,
  );

  /// OPENING, SERVICE or EMERGENCY.
  final String scheduleKind;
  final int dayOfWeek;
  final String opensAt;
  final String closesAt;

  Map<String, Object> toJson() => {
    'scheduleKind': scheduleKind,
    'dayOfWeek': dayOfWeek,
    'opensAt': opensAt,
    'closesAt': closesAt,
  };
}

/// API-40.21's list: one of the caller's claims. The reviewer is never named.
class ClaimSummary {
  const ClaimSummary({
    required this.id,
    required this.status,
    required this.businessId,
    this.hasMessage = false,
  });

  factory ClaimSummary.fromJson(Map<String, dynamic> json) => ClaimSummary(
    id: json['id'] as String,
    status: json['status'] as String,
    businessId: (json['target'] as Map<String, dynamic>)['businessId'] as String,
    // Missing from the API of the release before (BUG-045).
    hasMessage: json['hasMessage'] == true,
  );

  final String id;

  /// SM-02: DRAFT, SUBMITTED, IN_REVIEW, INFO_REQUESTED, APPROVED, REJECTED, WITHDRAWN, APPEALED,
  /// REVOKED or EXPIRED.
  final String status;

  /// The business the claim is about now (a claim can be moved to another, ST-053 §28.1).
  final String businessId;

  /// Whether the claim's screen has a message from our team now.
  final bool hasMessage;
}

/// `GET /v1/provider/live-status-options` (ST-054 design §9.2 item 3): what API-40.12 takes.
class LiveStatusOptions {
  const LiveStatusOptions({
    required this.durationsHours,
    required this.defaultHours,
    required this.askAfterMinutes,
  });

  factory LiveStatusOptions.fromJson(Map<String, dynamic> json) {
    final durations = (json['durationsHours'] as List<dynamic>).cast<int>();
    final defaultHours = json['defaultHours'] as int;
    // The server checks this at start; an answer that breaks it is one the app can't use.
    if (!durations.contains(defaultHours)) {
      throw const FormatException('defaultHours is not one of durationsHours');
    }
    return LiveStatusOptions(
      durationsHours: durations,
      defaultHours: defaultHours,
      askAfterMinutes: json['queuedChangeAskAfterMinutes'] as int,
    );
  }

  final List<int> durationsHours;

  /// The duration a quick tap on Today uses (2 h unless set, UX M6).
  final int defaultHours;

  /// How old a queued change may get before the phone asks first (DEC-060 item 4).
  final int askAfterMinutes;
}

/// API-40.12's answer: the status as saved, with the server's own end time.
class SavedLiveStatus {
  const SavedLiveStatus({required this.status, required this.expiresAt});

  factory SavedLiveStatus.fromJson(Map<String, dynamic> json) => SavedLiveStatus(
    status: json['status'] as String,
    expiresAt: DateTime.parse(json['expiresAt'] as String),
  );

  final String status;
  final DateTime expiresAt;
}
