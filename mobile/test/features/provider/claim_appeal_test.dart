import 'dart:async';

import 'package:dio/dio.dart' show DioException, RequestOptions;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/claim/appeal_screen.dart';
import 'package:itsnearby/features/provider/claim/claim_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-03's appeal (ST-054 m3a; UX SCR-MP-03 Appeal; PO AC-m3.3, AC-m3.6; PROV-03.2; security
// ST-053 S-68, S-73).

const _reason = 'My GST certificate shows this name.';

/// The claim screen of a rejection that can be appealed, then its Appeal.
Future<TodayApp> openAppeal(
  WidgetTester tester, {
  FutureOr<Object?> Function()? answer,
  String Function()? claimStatus,
}) async {
  final app = await openClaimScreen(
    tester,
    answer: (_) => claimDetailJson(
      status: claimStatus?.call() ?? 'REJECTED',
      isAppealable: true,
      appealBy: '2027-01-18T04:30:00Z',
    ),
    answers: {
      appealsPath(): (_) =>
          answer == null ? FakeResponse(201, claimDetailJson(status: 'APPEALED')) : answer(),
    },
  );
  await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Send appeal'));
  return app;
}

Future<void> enterReason(WidgetTester tester, String text) async {
  await tester.enterText(find.byType(TextField), text);
  await tester.pumpAndSettle();
}

Future<void> send(WidgetTester tester) async {
  await tester.tap(find.widgetWithText(FilledButton, 'Send appeal'));
  await tester.pumpAndSettle();
}

List<Object?> reasonsSent(TodayApp app) => [
  for (final request in app.api.requestsTo(appealsPath())) request.data,
];

void main() {
  testWidgets('the form: why, who reviews it, and a count of 2000', (tester) async {
    await openAppeal(tester);

    expect(find.byType(AppealScreen), findsOneWidget);
    expect(find.text('Why should we look again?'), findsOneWidget);
    expect(find.textContaining("Someone who didn't make this decision"), findsOneWidget);
    expect(find.text('0 of 2000 characters'), findsOneWidget);
    await enterReason(tester, 'abc');
    expect(find.text('3 of 2000 characters'), findsOneWidget);
    expect(tester.widget<TextField>(find.byType(TextField)).maxLength, 2000);
  });

  testWidgets('PROV-03.2: under 20 characters after trimming is refused before sending', (
    tester,
  ) async {
    final app = await openAppeal(tester);

    expect(find.text('Write at least 20 characters.'), findsNothing, reason: 'not before a try');
    await enterReason(tester, '   ${'a' * 19}   ');
    await send(tester);

    expect(find.text('Write at least 20 characters.'), findsOneWidget);
    expect(app.api.requestsTo(appealsPath()), isEmpty);
  });

  testWidgets('AC-m3.3: sent trimmed; the claim says so and is read again', (tester) async {
    var status = 'REJECTED';
    final app = await openAppeal(
      tester,
      claimStatus: () => status,
      answer: () {
        status = 'APPEALED';
        return FakeResponse(201, claimDetailJson(status: status));
      },
    );

    await enterReason(tester, '  $_reason\n');
    await send(tester);

    expect(reasonsSent(app), [
      {'reason': _reason},
    ]);
    expect(find.byType(AppealScreen), findsNothing);
    expect(find.text('Sent'), findsOneWidget);
    expect(find.text('Status: Appeal sent – being reviewed again'), findsOneWidget);
    expect(claimReads(app), 2);
  });

  testWidgets(
    'S-68: the same reason after a lost answer sends the same key; a new one, a new key',
    (tester) async {
      final app = await openAppeal(tester, answer: () => problem(503, 'unavailable'));

      await enterReason(tester, _reason);
      await send(tester);
      await send(tester);
      await enterReason(tester, '$_reason It is the same shop.');
      await send(tester);

      final keys = keysSentTo(app, appealsPath());
      expect(keys, hasLength(3));
      expect(keys[1], keys[0]);
      expect(keys[2], isNot(keys[0]));
      expect(find.text('Something went wrong. Try again.'), findsOneWidget);
      expect(find.byType(AppealScreen), findsOneWidget, reason: 'the reason stays as typed');
    },
  );

  testWidgets('S-68: after a definite refusal the same reason is a new attempt', (tester) async {
    final app = await openAppeal(tester, answer: () => problem(404, 'not_found'));

    await enterReason(tester, _reason);
    await send(tester);
    await send(tester);

    final keys = keysSentTo(app, appealsPath());
    expect(keys[1], isNot(keys[0]));
  });

  for (final code in ['appeal_not_allowed', 'invalid_state_transition']) {
    testWidgets('AC-m3.3: 422 $code: back to the claim, which is read again and says so', (
      tester,
    ) async {
      final app = await openAppeal(tester, answer: () => problem(422, code));

      await enterReason(tester, _reason);
      await send(tester);

      expect(find.byType(AppealScreen), findsNothing);
      expect(find.text("This claim has changed. Here's the latest."), findsOneWidget);
      expect(claimReads(app), 2);
    });
  }

  for (final (answer, text) in [
    (() => problem(409, 'claim_already_open'), 'You already have a claim for this business.'),
    (
      () => problem(409, 'conflict'),
      'You have 3 open claims. Withdraw one, or wait for a decision.',
    ),
    (() => problem(400, 'validation_failed'), 'Write at least 20 characters.'),
    (
      () => problem(404, 'not_found'),
      "We can't find this branch, or you don't have access to it any more.",
    ),
    (() => problem(429, 'rate_limited'), 'Too many changes. Try again later.'),
    // Same statuses, other codes: said as they came.
    (() => problem(409, 'idempotency_in_progress'), 'Something went wrong. Try again.'),
    (() => problem(422, 'evidence_required'), 'Something went wrong. Try again.'),
    (() => problem(400, 'bad_request'), 'Something went wrong. Try again.'),
  ]) {
    testWidgets('AC-m3.6: ${refusalName(answer())} says "$text" and keeps the reason', (
      tester,
    ) async {
      await openAppeal(tester, answer: answer);

      await enterReason(tester, _reason);
      await send(tester);

      expect(find.text(text), findsOneWidget);
      expect(find.text(_reason), findsOneWidget);
    });
  }

  testWidgets('no answer at all says so; typing clears it', (tester) async {
    await openAppeal(
      tester,
      answer: () =>
          throw DioException.connectionError(requestOptions: RequestOptions(), reason: 'offline'),
    );

    await enterReason(tester, _reason);
    await send(tester);
    expect(find.text("You're offline. Connect to the internet and try again."), findsOneWidget);

    await enterReason(tester, '$_reason!');
    expect(find.text("You're offline. Connect to the internet and try again."), findsNothing);
  });

  testWidgets('AC-m3.6: offline, Send is off and needs a connection', (tester) async {
    final app = await openAppeal(tester);

    goOffline(app);
    await tester.pumpAndSettle();
    await enterReason(tester, _reason);

    final button = tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Send appeal'));
    expect(button.onPressed, isNull);
    expect(find.text('Needs a connection'), findsOneWidget);
  });

  testWidgets('while it is sent, Send is off', (tester) async {
    final held = Completer<Object?>();
    await openAppeal(tester, answer: () => held.future);

    await enterReason(tester, _reason);
    await send(tester);
    final button = tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Send appeal'));
    expect(button.onPressed, isNull);

    held.complete(FakeResponse(201, claimDetailJson(status: 'APPEALED')));
    await tester.pumpAndSettle();
  });

  testWidgets('back without sending changes nothing', (tester) async {
    final app = await openAppeal(tester);

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(find.text('Status: Not approved'), findsOneWidget);
    expect(find.text('Sent'), findsNothing);
    expect(claimReads(app), 1);
  });

  testWidgets('leaving both screens at once changes nothing', (tester) async {
    final app = await openAppeal(tester);

    leaveToToday(tester);
    await tester.pumpAndSettle();

    expect(find.byType(AppealScreen), findsNothing);
    expect(claimReads(app), 1);
    expect(tester.takeException(), isNull);
  });

  testWidgets('an appeal sent after the claim screen under it went changes nothing', (
    tester,
  ) async {
    final app = await openAppeal(tester);
    final claimRoute = ModalRoute.of(
      tester.element(find.byType(ClaimScreen, skipOffstage: false)),
    )!;
    tester.state<NavigatorState>(find.byType(Navigator).first).removeRoute(claimRoute);
    await tester.pumpAndSettle();
    expect(find.byType(ClaimScreen, skipOffstage: false), findsNothing);

    await enterReason(tester, _reason);
    await send(tester);

    expect(find.byType(AppealScreen), findsNothing);
    expect(reasonsSent(app), hasLength(1));
    expect(claimReads(app), 1);
    expect(tester.takeException(), isNull);
  });

  for (final (label, answer) in [
    ('sent', () => FakeResponse(201, claimDetailJson(status: 'APPEALED'))),
    ('refused', () => problem(500, 'internal')),
    ('changed', () => problem(422, 'appeal_not_allowed')),
  ]) {
    testWidgets('an answer after the appeal was left ($label) changes nothing', (tester) async {
      final held = Completer<Object?>();
      final app = await openAppeal(tester, answer: () => held.future);

      await enterReason(tester, _reason);
      await send(tester);
      await tester.pageBack();
      await tester.pumpAndSettle();
      held.complete(answer());
      await tester.pumpAndSettle();

      expect(find.text('Status: Not approved'), findsOneWidget);
      expect(claimReads(app), 1);
      expect(tester.takeException(), isNull);
    });
  }
}
