import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/features/provider/status/live_status_change_state.dart';
import 'package:itsnearby/features/provider/status/status_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart' show Locale;

void main() {
  final strings = lookupAppLocalizations(const Locale('en'));
  final now = DateTime.utc(2026, 12, 20, 6, 30);

  String failureOf(ApiProblem problem, {DateTime? tryAgainAt}) =>
      failureTextOf(strings, ChangeFailed(problem, tryAgainAt: tryAgainAt), now);

  group('a refused change says why (UX SCR-MP-04)', () {
    test('429 counts down to its Retry-After, or asks to try later without one', () {
      const limited = ApiProblem(429, 'rate_limited');

      expect(
        failureOf(limited, tryAgainAt: now.add(const Duration(seconds: 65))),
        contains('1:05'),
      );
      expect(failureOf(limited), strings.mpCommonTryLater);
    });

    test('no access, no connection, and anything else', () {
      expect(failureOf(const ApiProblem(404, 'not_found')), strings.mpCommonNoAccess);
      expect(failureOf(ApiProblem.network), strings.mpCommonNetwork);
      expect(failureOf(const ApiProblem(500, 'internal')), strings.genericError);
    });
  });
}
