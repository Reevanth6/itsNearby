import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/today/today_providers.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-03's withdrawal (ST-054 m3a; UX U39; PO AC-m3.4, AC-m3.6; security S-8, ST-053 S-68).

void main() {
  testWidgets('the dialog says what happens, and Keep my claim sends nothing (U39)', (
    tester,
  ) async {
    final app = await openClaimScreen(tester);

    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Withdraw claim'));

    expect(find.text('Withdraw your claim for Ravi Stores?'), findsOneWidget);
    expect(find.textContaining("We'll stop reviewing it."), findsOneWidget);
    final keep = tester.widget<TextButton>(find.widgetWithText(TextButton, 'Keep my claim'));
    expect(keep.autofocus, isTrue);
    await tester.tap(find.text('Keep my claim'));
    await tester.pumpAndSettle();

    expect(find.byType(AlertDialog), findsNothing);
    expect(app.api.requestsTo(withdrawPath()), isEmpty);
  });

  testWidgets('a claim never submitted: the dialog says that its files and note go (DEC-100)', (
    tester,
  ) async {
    await openClaimScreen(tester, claim: claimDetailJson(status: 'DRAFT'));

    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Withdraw claim'));

    expect(
      find.textContaining("We'll delete its files and your note, and this can't be undone."),
      findsOneWidget,
    );
    expect(find.textContaining("We'll stop reviewing it."), findsNothing);
  });

  testWidgets('a dismissed dialog sends nothing', (tester) async {
    final app = await openClaimScreen(tester);

    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Withdraw claim'));
    await tester.tapAt(const Offset(4, 4));
    await tester.pumpAndSettle();

    expect(find.byType(AlertDialog), findsNothing);
    expect(app.api.requestsTo(withdrawPath()), isEmpty);
  });

  testWidgets('AC-m3.4: withdrawn, said in the screen, and the claim and Today read again', (
    tester,
  ) async {
    var status = 'IN_REVIEW';
    final app = await openClaimScreen(
      tester,
      answer: (_) => claimDetailJson(status: status),
      answers: {
        withdrawPath(): (_) {
          status = 'WITHDRAWN';
          return claimDetailJson(status: status);
        },
      },
    );
    final claimsReads = app.api.requestsTo(claimsPath).length;
    final businessReads = app.api.requestsTo(businessesPath).length;

    await withdraw(tester);

    expect(app.api.requestsTo(withdrawPath()).single.method, 'POST');
    expect(find.text('Claim withdrawn'), findsOneWidget);
    expect(find.bySemanticsLabel('Status: Withdrawn by you'), findsOneWidget);
    expect(claimReads(app), 2);

    // Riverpod pauses a hidden screen's reads: Today reads again when it is back in view.
    leaveToToday(tester);
    await tester.pumpAndSettle();
    expect(app.api.requestsTo(claimsPath).length, claimsReads + 1);
    expect(app.api.requestsTo(businessesPath).length, businessReads + 1);
  });

  testWidgets('S-68: a lost answer is retried with the same key; a definite one ends it', (
    tester,
  ) async {
    final answers = [
      () => problem(503, 'unavailable'),
      () => problem(409, 'idempotency_in_progress'),
      () => problem(500, 'internal'),
      () => problem(404, 'not_found'),
      () => problem(500, 'internal'),
    ];
    final app = await openClaimScreen(
      tester,
      answers: {withdrawPath(): (_) => answers.removeAt(0)()},
    );

    for (var attempt = 0; attempt < 5; attempt++) {
      await withdraw(tester);
    }

    final keys = keysSentTo(app, withdrawPath());
    expect(keys, hasLength(5));
    expect(keys.take(4).toSet(), hasLength(1), reason: 'the same attempt until the 404');
    expect(keys.last, isNot(keys.first), reason: 'a new attempt after a definite answer');
  });

  testWidgets('a withdrawal from another status is a new attempt', (tester) async {
    var status = 'IN_REVIEW';
    final app = await openClaimScreen(
      tester,
      answer: (_) => claimDetailJson(status: status),
      answers: {withdrawPath(): (_) => problem(503, 'unavailable')},
    );

    await withdraw(tester);
    status = 'INFO_REQUESTED';
    app.container.invalidate(claimProvider('claim-1'));
    await tester.pumpAndSettle();
    await withdraw(tester);

    final keys = keysSentTo(app, withdrawPath());
    expect(keys.first, isNot(keys.last));
  });

  testWidgets('422 invalid_state_transition: someone acted first; read again, and said', (
    tester,
  ) async {
    final app = await openClaimScreen(
      tester,
      answers: {withdrawPath(): (_) => problem(422, 'invalid_state_transition')},
    );

    await withdraw(tester);

    expect(find.text("This claim has changed. Here's the latest."), findsOneWidget);
    expect(claimReads(app), 2);
  });

  for (final (answer, text) in [
    (() => problem(404, 'not_found'), "We can't find this page, or you don't have access to it."),
    (() => problem(429, 'rate_limited'), 'Too many changes. Try again later.'),
    (() => problem(500, 'internal'), 'Something went wrong. Try again.'),
    // Same statuses, other codes: said as they came, not read as "changed".
    (() => problem(422, 'validation_failed'), 'Something went wrong. Try again.'),
    (() => problem(409, 'idempotency_in_progress'), 'Something went wrong. Try again.'),
  ]) {
    testWidgets('AC-m3.6: ${refusalName(answer())} says "$text", and no read again', (
      tester,
    ) async {
      final app = await openClaimScreen(tester, answers: {withdrawPath(): (_) => answer()});

      await withdraw(tester);

      expect(find.text(text), findsOneWidget);
      expect(claimReads(app), 1);
    });
  }

  testWidgets('AC-m3.6: offline, the actions need a connection and nothing is queued', (
    tester,
  ) async {
    final app = await openClaimScreen(
      tester,
      claim: claimDetailJson(status: 'REJECTED', isAppealable: true),
    );

    goOffline(app);
    await tester.pumpAndSettle();
    await tester.scrollUntilVisible(
      find.widgetWithText(FilledButton, 'Write your appeal'),
      200,
      scrollable: find.byType(Scrollable).first,
    );

    final appeal = tester.widget<FilledButton>(
      find.widgetWithText(FilledButton, 'Write your appeal'),
    );
    expect(appeal.onPressed, isNull);
    expect(find.text('Needs a connection'), findsOneWidget);
  });

  testWidgets('offline, Withdraw is off too', (tester) async {
    final app = await openClaimScreen(tester);

    goOffline(app);
    await tester.pumpAndSettle();

    final button = tester.widget<OutlinedButton>(
      find.widgetWithText(OutlinedButton, 'Withdraw claim'),
    );
    expect(button.onPressed, isNull);
    expect(find.text('Needs a connection'), findsOneWidget);
    expect(app.api.requestsTo(withdrawPath()), isEmpty);
  });

  testWidgets('a status with no send has no connection line offline', (tester) async {
    final app = await openClaimScreen(tester, claim: claimDetailJson(status: 'APPEALED'));

    goOffline(app);
    await tester.pumpAndSettle();

    expect(find.text('Needs a connection'), findsNothing);
  });

  testWidgets('while it is sent, Withdraw is off', (tester) async {
    final held = Completer<Object?>();
    await openClaimScreen(tester, answers: {withdrawPath(): (_) => held.future});

    await withdraw(tester);
    final button = tester.widget<OutlinedButton>(
      find.widgetWithText(OutlinedButton, 'Withdraw claim'),
    );
    expect(button.onPressed, isNull);

    held.complete(claimDetailJson(status: 'WITHDRAWN'));
    await tester.pumpAndSettle();
  });

  for (final (label, answer) in [
    ('withdrawn', () => claimDetailJson(status: 'WITHDRAWN')),
    ('refused', () => problem(500, 'internal')),
  ]) {
    testWidgets('an answer that comes after the screen was left ($label) changes nothing', (
      tester,
    ) async {
      final held = Completer<Object?>();
      final app = await openClaimScreen(tester, answers: {withdrawPath(): (_) => held.future});

      await withdraw(tester);
      leaveToToday(tester);
      await tester.pumpAndSettle();
      final claimsReads = app.api.requestsTo(claimsPath).length;
      held.complete(answer());
      await tester.pumpAndSettle();

      expect(find.text('Your claim'), findsNothing);
      expect(app.api.requestsTo(claimsPath).length, claimsReads);
      expect(tester.takeException(), isNull);
    });
  }

  testWidgets('a refused withdrawal is said in sight, though the button is far below (A-UX3)', (
    tester,
  ) async {
    await openClaimScreen(
      tester,
      claim: claimDetailJson(status: 'INFO_REQUESTED'),
      answers: {withdrawPath(): (_) => problem(503, 'unavailable')},
    );
    await withdraw(tester);

    expect(find.text('Something went wrong. Try again.').hitTestable(), findsOneWidget);
  });
}
