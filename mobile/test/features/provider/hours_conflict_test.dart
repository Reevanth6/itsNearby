import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/hours/time_buttons.dart';

import '../../support/test_app.dart';
import 'hours_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-04's weekly hours when someone saved first: a 412 (ST-054 m2b; PO AC-m2.6; architect m2b
// review). Saving itself is in hours_save_test.dart.

final _opening = intervalJson(1, '09:00', '13:00');
final _emergency = intervalJson(6, '22:00', '02:00', kind: 'EMERGENCY');

/// Monday's first range now opens at the next pick.
Future<void> _editMonday(WidgetTester tester) => tapIn(tester, 1, find.textContaining('Opens'));

void main() {
  group('someone saved first: 412 (AC-m2.6)', () {
    testWidgets('the edits stay, the hours are read again, and a save goes over the new version', (
      tester,
    ) async {
      final picks = FakeTimePicks()..add(10);
      var saves = 0;
      var reads = 0;
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [_opening, _emergency],
        picks: picks,
        answers: {
          // The read after the 412: someone changed the emergency hours and Tuesday's opening.
          schedulePath(): (_) => ++reads == 1
              ? scheduleJson(regularHours: [_opening, _emergency])
              : scheduleJson(
                  version: 9,
                  regularHours: [
                    _opening,
                    intervalJson(2, '08:00', '12:00'),
                    intervalJson(6, '20:00', '23:00', kind: 'EMERGENCY'),
                  ],
                ),
          hoursPath(): (_) => ++saves == 1
              ? const FakeResponse(412, {'code': 'version_conflict'})
              : {'id': 'branch-1', 'version': 10},
        },
      );
      await _editMonday(tester);

      await save(tester);

      expect(reads, 2, reason: 'the screen and Today share one read after the 412');
      expect(
        find.text('This was changed by someone else – reload to see the latest.'),
        findsOneWidget,
      );
      expect(inDay(1, find.text(clock('Opens 10:00 AM'))), findsOneWidget, reason: 'kept');
      expect(
        inDay(6, find.text(clock('Opens 8:00 PM')), section: 1),
        findsOneWidget,
        reason: 'a kind the user did not edit is brought up to date',
      );
      expect(
        inDay(2, find.text('Set times')),
        findsOneWidget,
        reason: 'opening was edited: it stays as the user left it',
      );
      expect(inDay(2, find.byType(TimeButtons)), findsNothing);

      await save(tester);
      final second = api.requestsTo(hoursPath()).last;
      expect(second.headers['If-Match'], '"9"');
      expect(second.data, {
        'regular': [
          intervalJson(1, '10:00', '13:00'),
          intervalJson(6, '20:00', '23:00', kind: 'EMERGENCY'),
        ],
      });
      expect(find.textContaining('changed by someone else'), findsNothing);
    });

    testWidgets("a 412 has Today read the branch's hours again (architect m2b review)", (
      tester,
    ) async {
      final picks = FakeTimePicks()..add(10);
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [_opening],
        picks: picks,
        answers: {
          hoursPath(): (_) => const FakeResponse(412, {'code': 'version_conflict'}),
        },
      );
      final branchReads = api.requestsTo(branchesPath()).length;
      await _editMonday(tester);

      await save(tester);
      expect(inDay(1, find.text(clock('Opens 10:00 AM'))), findsOneWidget, reason: 'kept');
      await leave(tester);

      expect(
        api.requestsTo(branchesPath()),
        hasLength(branchReads + 1),
        reason: 'back on Today, its branches are read again',
      );
    });

    testWidgets('Reload the latest drops the edits for what was read', (tester) async {
      final picks = FakeTimePicks()..add(10);
      var reads = 0;
      await openHours(
        tester,
        regularHours: [_opening],
        picks: picks,
        answers: {
          schedulePath(): (_) => ++reads == 1
              ? scheduleJson(regularHours: [_opening])
              : scheduleJson(version: 9, regularHours: [intervalJson(1, '07:00', '13:00')]),
          hoursPath(): (_) => const FakeResponse(412, {'code': 'version_conflict'}),
        },
      );
      await _editMonday(tester);
      await save(tester);

      await tester.tap(find.text('Reload the latest (your unsaved changes will be lost)'));
      await tester.pumpAndSettle();

      expect(inDay(1, find.text(clock('Opens 7:00 AM'))), findsOneWidget);
      expect(find.textContaining('changed by someone else'), findsNothing);
      expect(isSaveOn(tester), isFalse);
    });

    testWidgets('a read again that fails still says so; the next save meets the 412 again', (
      tester,
    ) async {
      final picks = FakeTimePicks()..add(10);
      var reads = 0;
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [_opening],
        picks: picks,
        answers: {
          schedulePath(): (_) => ++reads == 1
              ? scheduleJson(regularHours: [_opening])
              : const FakeResponse(500, {'code': 'internal'}),
          hoursPath(): (_) => const FakeResponse(412, {'code': 'version_conflict'}),
        },
      );
      await _editMonday(tester);

      await save(tester);
      await save(tester);

      expect(find.textContaining('changed by someone else'), findsOneWidget);
      expect(
        [for (final request in api.requestsTo(hoursPath())) request.headers['If-Match']],
        ['"3"', '"3"'],
      );
    });
  });
}
