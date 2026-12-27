import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_client.dart';
import '../api_problem.dart';
import '../device_id.dart';
import 'report.dart';

/// What became of a report. The words are the screen's.
sealed class ReportAnswer {
  const ReportAnswer();
}

final class ReportTaken extends ReportAnswer {
  const ReportTaken({required this.isShopAsked});

  final bool isShopAsked;
}

/// The shop, or its item, isn't public any more.
final class ReportTargetGone extends ReportAnswer {
  const ReportTargetGone();
}

/// A day's limit: this phone's, its address's, the shop's or everyone's; which one isn't told.
final class ReportLimited extends ReportAnswer {
  const ReportLimited();
}

final class ReportOffline extends ReportAnswer {
  const ReportOffline();
}

final class ReportFailed extends ReportAnswer {
  const ReportFailed();
}

const reportDeviceIdKey = 'itsnearby.reportDeviceId';

/// Tells one person's reports from another's, for the day's limit. Never the id that signing in
/// sends (`SessionStore.deviceId`): that one leads to an account.
final reportDeviceIdProvider = Provider<SecureDeviceId>((ref) => SecureDeviceId(reportDeviceIdKey));

/// API-70.7 as a customer sends it (ST-071 design §3, §4): always as a guest, whoever is signed in,
/// so nothing in it can lead to a person. Sent twice, it is one report: the API knows the same
/// phone and changes its words, so there is no Idempotency-Key.
class ReportApi {
  const ReportApi(this._api, this._deviceId);

  final Dio _api;
  final SecureDeviceId _deviceId;

  /// About a shop, or about its [offerId].
  Future<ReportAnswer> send(
    String branchId,
    ReportReason reason, {
    String? offerId,
    String details = '',
  }) async {
    try {
      final answer = await _api.post<Object?>(
        '/v1/reports',
        data: {
          'branchId': branchId,
          'offerId': ?offerId,
          'reason': reason.apiName,
          if (details.isNotEmpty) 'details': details,
        },
        options: Options(headers: {'X-Device-Id': await _deviceId.read()}),
      );
      return ReportTaken(
        isShopAsked: switch (answer.data) {
          {'isShopAsked': true} => true,
          _ => false,
        },
      );
    } on DioException catch (error) {
      final problem = ApiProblem.fromDio(error);
      return switch (problem.status) {
        404 => const ReportTargetGone(),
        429 => const ReportLimited(),
        _ => problem.code == ApiProblem.network.code ? const ReportOffline() : const ReportFailed(),
      };
    }
  }
}

final reportApiProvider = Provider<ReportApi>(
  (ref) => ReportApi(ref.watch(dioProvider), ref.watch(reportDeviceIdProvider)),
);
