import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

const _saved = {'status': 'BUSY', 'expiresAt': '2026-12-20T08:31:00Z'};

void main() {
  testWidgets('a tap sets the status for the default duration and shows the server end time', (
    tester,
  ) async {
    final answer = Completer<Object?>();
    final (:api, container: _) = await openToday(
      tester,
      answers: {liveStatusPath(): (_) => answer.future},
    );

    await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
    await tester.pump();
    expect(find.text('Setting status…'), findsOneWidget);
    expect(find.byType(CircularProgressIndicator), findsOneWidget, reason: 'on the tapped button');
    final available = tester.widget<OutlinedButton>(
      find.widgetWithText(OutlinedButton, 'Available'),
    );
    expect(available.onPressed, isNull, reason: 'one change at a time');

    answer.complete(_saved);
    await tester.pumpAndSettle();

    final request = api.requestsTo(liveStatusPath()).single;
    expect(request.method, 'PUT');
    expect(request.data, {'status': 'BUSY', 'durationHours': 4});
    expect(request.headers['Idempotency-Key'], isNotNull);
    expect(
      find.text(
        clock(
          'Status set: Busy until 2:01 PM. After this time customers see “Not recently confirmed”.',
        ),
      ),
      findsOneWidget,
      reason: "the server's end time, not the estimate",
    );
    expect(api.requestsTo(branchesPath()), hasLength(2), reason: 'the list reads the new state');
  });

  group('a change that fails says why', () {
    Future<void> failWith(WidgetTester tester, Object Function(RequestOptions) answer) async {
      await openToday(tester, answers: {liveStatusPath(): answer});
      await tester.tap(find.widgetWithText(OutlinedButton, 'Available'));
      await tester.pumpAndSettle();
    }

    testWidgets('429 with Retry-After: the wait, as mm:ss', (tester) async {
      await failWith(
        tester,
        (_) => const FakeResponse(
          429,
          {'code': 'rate_limited'},
          {
            'retry-after': ['65'],
          },
        ),
      );
      expect(find.text('Too many changes. Try again in 1:05.'), findsOneWidget);
    });

    testWidgets('nothing can be set until the wait is over', (tester) async {
      var now = todayNow;
      await openToday(
        tester,
        clock: () => now,
        answers: {liveStatusPath(): (_) => problem(429, 'rate_limited', retryAfterSeconds: 65)},
      );
      await tester.tap(find.widgetWithText(OutlinedButton, 'Available'));
      await tester.pumpAndSettle();
      bool isOn(Type type, String label) =>
          tester.widget<ButtonStyleButton>(find.widgetWithText(type, label)).onPressed != null;
      expect(isOn(OutlinedButton, 'Busy'), isFalse);
      expect(isOn(TextButton, 'Change'), isFalse);

      now = todayNow.add(const Duration(seconds: 66));
      await tester.pump(const Duration(seconds: 1));
      await tester.pumpAndSettle();

      expect(find.textContaining('Try again in'), findsNothing);
      expect(isOn(OutlinedButton, 'Busy'), isTrue);
      expect(isOn(TextButton, 'Change'), isTrue);
    });

    testWidgets('429 without it: later', (tester) async {
      await failWith(tester, (_) => const FakeResponse(429, {'code': 'rate_limited'}));
      expect(find.text('Too many changes. Try again later.'), findsOneWidget);
    });

    testWidgets("422: customers can't see a status there now (D037)", (tester) async {
      await failWith(tester, (_) => problem(422, 'invalid_state_transition'));
      expect(
        find.text('Live status can be set only while the business is open and managed.'),
        findsOneWidget,
      );
    });

    testWidgets('anything else: the general message', (tester) async {
      await failWith(tester, (_) => problem(400, 'validation_failed'));
      expect(find.text('Something went wrong. Try again.'), findsOneWidget);
    });
  });

  group('the branch is no longer the caller\'s (AC-m1.8)', () {
    testWidgets('says so, reads the roles again and reopens the business switcher', (tester) async {
      final (:api, container: _) = await openToday(
        tester,
        answers: {
          businessesPath: (_) => {
            'items': [businessJson(), businessJson(id: 'business-2', name: 'Asha Clinic')],
          },
          liveStatusPath(): (_) => const FakeResponse(404, {'code': 'not_found'}),
        },
      );
      final refreshes = api.requestsTo('/v1/auth/token/refresh').length;

      await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
      await tester.pumpAndSettle();

      expect(
        find.text("We can't find this branch, or you don't have access to it any more."),
        findsWidgets,
      );
      expect(api.requestsTo('/v1/auth/token/refresh'), hasLength(refreshes + 1));
      expect(api.requestsTo(businessesPath), hasLength(2));
      expect(find.text('Choose a business'), findsOneWidget);
    });

    testWidgets('with one business left, no switcher opens', (tester) async {
      await openToday(
        tester,
        answers: {
          liveStatusPath(): (_) => const FakeResponse(403, {'code': 'forbidden'}),
        },
      );

      await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
      await tester.pumpAndSettle();

      expect(
        find.widgetWithText(
          SnackBar,
          "We can't find this branch, or you don't have access to it any more.",
        ),
        findsOneWidget,
      );
      expect(find.text('Choose a business'), findsNothing);
    });

    testWidgets('a refresh that can not reach the API keeps the session', (tester) async {
      final (:api, container: _) = await openToday(
        tester,
        answers: {
          liveStatusPath(): (_) => const FakeResponse(404, {'code': 'not_found'}),
        },
      );
      api.answers['/v1/auth/token/refresh'] = (_) => const FakeResponse(503, {'code': 'busy'});

      await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
      await tester.pumpAndSettle();

      expect(find.byTooltip('Account'), findsOneWidget, reason: 'still signed in');
    });
  });
}
