import 'dart:math';

import 'package:dio/dio.dart' show CancelToken;
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../random_id.dart';
import '../session.dart';
import 'live_status_queue.dart';
import 'provider_models.dart';
import 'shop_report.dart';

/// API-40.12's body for a status that lasts until the branch closes (DEC-054 item 2).
const _untilClosing = 'CLOSING';

/// API-40.21's largest page.
const _claimPageLimit = 50;

/// API-40.21 lists claims in every status, newest first, and has no status filter, so an open
/// claim can sit behind closed ones: the list is read to its end, up to this many pages (500
/// claims, far above what one person makes; PROV-01.3 caps the open ones).
const _maxClaimPages = 10;

/// The provider API calls provider mode makes (ST-054 m1, m2), as the signed-in user. Each fails
/// with an `ApiProblem`, also for an answer it can't read.
class ProviderApi {
  ProviderApi(this._session, {Random? random}) : _random = random ?? Random.secure();

  final SessionNotifier _session;
  final Random _random;

  /// API-40.1: every business the caller holds a role on or created as a draft.
  Future<List<MyBusiness>> myBusinesses() =>
      _session.readSignedIn('/v1/provider/businesses', (json) => _items(json, MyBusiness.fromJson));

  /// API-40.6b: the branches of [businessId] the caller may see, named in [languageCode].
  Future<List<BranchSummary>> branches(String businessId, String languageCode) =>
      _session.readSignedIn(
        '/v1/provider/businesses/${Uri.encodeComponent(businessId)}/branches',
        (json) => _items(json, BranchSummary.fromJson),
        queryParameters: {'lang': languageCode},
      );

  /// API-40.21's list: the caller's claims, newest first, every page of it.
  Future<List<ClaimSummary>> myClaims() async {
    final claims = <ClaimSummary>[];
    String? cursor;
    for (var page = 0; page < _maxClaimPages; page++) {
      final (items, next) = await _session.readSignedIn(
        '/v1/provider/claims',
        (json) => (_items(json, ClaimSummary.fromJson), json['nextCursor'] as String?),
        queryParameters: {'limit': '$_claimPageLimit', 'cursor': ?cursor},
      );
      claims.addAll(items);
      if (next == null) break;
      cursor = next;
    }
    return claims;
  }

  /// API-40.21's item: one of the caller's claims; 404 when it isn't theirs.
  Future<ProviderClaim> claim(String claimId) =>
      _session.readSignedIn(_claimPath(claimId), ProviderClaim.fromJson);

  /// SM-02's withdrawal by the claimant (Idem): the same [idempotencyKey] on a retry of the same
  /// attempt, so a lost answer is never a second withdrawal.
  Future<ProviderClaim> withdrawClaim(String claimId, {required String idempotencyKey}) =>
      _session.writeSignedIn(
        'POST',
        '${_claimPath(claimId)}/withdraw',
        ProviderClaim.fromJson,
        body: const <String, Object>{},
        headers: {'Idempotency-Key': idempotencyKey},
      );

  /// API-40.23 (Idem): an appeal of a rejection with its [reason] (PROV-03.2) and the files added
  /// since the rejection (ST-093). The API compares a retry's raw body, so a caller sends
  /// [evidenceIds] in the same order each time.
  Future<ProviderClaim> appealClaim(
    String claimId,
    String reason, {
    required List<String> evidenceIds,
    required String idempotencyKey,
  }) => _session.writeSignedIn(
    'POST',
    '${_claimPath(claimId)}/appeals',
    ProviderClaim.fromJson,
    body: {'reason': reason, 'evidenceIds': evidenceIds},
    headers: {'Idempotency-Key': idempotencyKey},
  );

  /// The durations API-40.12 takes, and the one a quick tap uses.
  Future<LiveStatusOptions> liveStatusOptions() =>
      _session.readSignedIn('/v1/provider/live-status-options', LiveStatusOptions.fromJson);

  /// The schedule read of [branchId] (design §9.2 item 4): its live status, tag and open-now.
  Future<BranchSchedule> branchSchedule(String branchId) =>
      _session.readSignedIn('${_branchPath(branchId)}/schedule', BranchSchedule.fromJson);

  /// API-40.10: [intervals] replace every kind of [branchId]'s weekly hours, over [version] as
  /// read (`If-Match`), so a change made elsewhere since answers 412. Gives the branch's new
  /// version.
  Future<int> setHours(String branchId, int version, List<WeeklyInterval> intervals) =>
      _session.writeSignedIn(
        'PUT',
        '${_branchPath(branchId)}/hours',
        (json) => json['version'] as int,
        body: {
          'regular': [for (final interval in intervals) interval.toJson()],
        },
        headers: {'If-Match': '"$version"'},
      );

  /// API-40.11's add: [entry] on [branchId]. A retry of the same [entry] after an answer that
  /// wasn't definite sends the same [idempotencyKey], so it can't be added twice (S-68).
  Future<ProviderSpecialHours> addSpecialHours(
    String branchId,
    SpecialHoursEntry entry, {
    required String idempotencyKey,
  }) => _session.writeSignedIn(
    'POST',
    _specialHoursPath(branchId),
    ProviderSpecialHours.fromJson,
    body: entry.toJson(),
    headers: {'Idempotency-Key': idempotencyKey},
  );

  /// API-40.11's delete: a row that has started is ended yesterday instead (DEC-054).
  Future<void> removeSpecialHours(String branchId, String specialHoursId) => _session.sendSignedIn(
    'DELETE',
    '${_specialHoursPath(branchId)}/${Uri.encodeComponent(specialHoursId)}',
  );

  /// A new `Idempotency-Key` (API-03): one per tap, kept by a change that is queued.
  String newIdempotencyKey() => randomUuid(_random);

  /// API-40.12 for a tap made online: [status] on [branchId] for [hours], or until closing when
  /// [hours] is null. No `If-Match`: the last tap wins, as on the web (architect F3). A retry the
  /// session makes after a 401 sends the same [idempotencyKey], so it can't set it twice.
  Future<SavedLiveStatus> setLiveStatus(
    String branchId,
    String status,
    int? hours, {
    required String idempotencyKey,
    CancelToken? cancelToken,
  }) => _session.writeSignedIn(
    'PUT',
    _liveStatusPath(branchId),
    SavedLiveStatus.fromJson,
    body: {'status': status, if (hours == null) 'until': _untilClosing else 'durationHours': hours},
    headers: {'Idempotency-Key': idempotencyKey},
    cancelToken: cancelToken,
  );

  /// API-40.12 for a queued change: its first body and key, over the status it was tapped on
  /// (`If-Match`, design §9.3), so a status changed meanwhile answers 412.
  Future<SavedLiveStatus> sendQueued(QueuedLiveStatus change, {CancelToken? cancelToken}) =>
      _session.writeSignedIn(
        'PUT',
        _liveStatusPath(change.branchId),
        SavedLiveStatus.fromJson,
        body: change.body,
        headers: {
          'Idempotency-Key': change.idempotencyKey,
          'If-Match': '"${change.liveStatusTag}"',
        },
        cancelToken: cancelToken,
      );

  /// API-40.12's DELETE: the branch has no live status after it.
  Future<void> clearLiveStatus(String branchId, {CancelToken? cancelToken}) =>
      _session.sendSignedIn('DELETE', _liveStatusPath(branchId), cancelToken: cancelToken);

  /// API-70.9: what customers say is wrong with [businessId]'s branches (ST-071).
  Future<List<ShopReport>> shopReports(String businessId) => _session.readSignedIn(
    _reportsPath,
    (json) => _items(json, ShopReport.of).nonNulls.toList(),
    queryParameters: {'businessId': businessId},
  );

  /// API-70.10: the shop's answer to [report] as it was read (`If-Match`), so one settled since
  /// answers 412 or 422, and one sent twice changes nothing.
  Future<void> answerShopReport(ShopReport report, ShopAnswer answer) => _session.sendSignedIn(
    'POST',
    '$_reportsPath/${Uri.encodeComponent(report.id)}/response',
    body: {'answer': answer.apiName},
    headers: {'If-Match': '"${report.version}"'},
  );

  static const _reportsPath = '/v1/provider/reports';

  static String _branchPath(String branchId) =>
      '/v1/provider/branches/${Uri.encodeComponent(branchId)}';

  static String _claimPath(String claimId) => '/v1/provider/claims/${Uri.encodeComponent(claimId)}';

  static String _specialHoursPath(String branchId) => '${_branchPath(branchId)}/special-hours';

  static String _liveStatusPath(String branchId) => '${_branchPath(branchId)}/live-status';

  static List<T> _items<T>(Map<String, dynamic> json, T Function(Map<String, dynamic>) read) => [
    for (final item in json['items'] as List<dynamic>) read(item as Map<String, dynamic>),
  ];
}

final providerApiProvider = Provider<ProviderApi>(
  (ref) => ProviderApi(ref.watch(sessionProvider.notifier)),
);
