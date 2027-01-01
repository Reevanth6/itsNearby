import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/screen_privacy.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/provider/claim/claim_screen.dart';
import 'package:itsnearby/features/provider/claim/reply_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';
import 'claim_evidence_support.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';

// SCR-MP-03 when another account signs in (ST-054 m3b, m3c; security S-18, S-9, S-22, S-23): the
// screen closes for Today, so the run stops and the copy kept for Try again goes, and nothing of
// one account is shown or sent as another's.

void main() {
  // Not awaited: the sign-in runs on the test's fake clock, which only pumping moves.
  void signInAnother(EvidenceApp opened) {
    opened.app.api.userId = 'user-2';
    unawaited(
      opened.app.container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456'),
    );
  }

  testWidgets('another account signed in while the file is sent: the send stops', (tester) async {
    final opened = await openEvidence(tester);
    // The claim's documents are named and chosen on this screen: kept out of screenshots.
    expect(
      find.ancestor(of: find.byType(Scaffold), matching: find.byType(PrivateScreen)),
      findsOneWidget,
    );
    opened.store.hold = Completer<void>();
    await fillForm(tester);
    await tester.tap(find.widgetWithText(OutlinedButton, 'Choose a file'));
    await runBriefly(tester);
    expect(opened.store.requests, hasLength(1));

    signInAnother(opened);
    await tester.pumpAndSettle();

    expect(opened.store.closedWithForce, isTrue);
    expect(opened.app.api.requestsTo(completePath), isEmpty);
    expect(opened.cache.forgotten, [picked]);
  });

  testWidgets('another account signed in after a lost connection: no Try again, the copy goes', (
    tester,
  ) async {
    final opened = await openEvidence(tester);
    opened.store.failure = DioExceptionType.connectionError;
    await fillForm(tester);
    await chooseFile(tester);
    expect(find.widgetWithText(OutlinedButton, 'Try again'), findsOneWidget);
    expect(opened.cache.forgotten, isEmpty);

    signInAnother(opened);
    await tester.pumpAndSettle();

    expect(find.widgetWithText(OutlinedButton, 'Try again'), findsNothing);
    expect(opened.cache.forgotten, [picked]);
  });

  testWidgets("another account signed in: the claim screen closes, Today shows the new one's", (
    tester,
  ) async {
    final opened = await openEvidence(tester);

    signInAnother(opened);
    await tester.pumpAndSettle();

    expect(find.byType(ClaimScreen), findsNothing);
    expect(find.text('Your documents'), findsNothing);
  });

  testWidgets('the reply is as private as its claim, and closes with it for another account', (
    tester,
  ) async {
    final opened = await openEvidence(tester);
    await tapAndSettle(tester, find.text('Write your reply'));
    await tester.enterText(find.byType(TextField), 'My own words.');
    await tester.pumpAndSettle();
    expect(find.byType(ReplyScreen), findsOneWidget);
    expect(find.byType(PrivateScreen, skipOffstage: false), findsOneWidget);

    signInAnother(opened);
    await tester.pumpAndSettle();

    expect(find.byType(ReplyScreen), findsNothing);
    expect(find.byType(ClaimScreen, skipOffstage: false), findsNothing);
    expect(find.text('My own words.', skipOffstage: false), findsNothing);
  });

  testWidgets('a removal answered after a switch says nothing (S-22)', (tester) async {
    final answer = Completer<Object?>();
    final opened = await openEvidence(
      tester,
      evidence: [evidenceJson(id: 'since', createdAt: '2026-12-20T05:00:00Z')],
      answers: {'${claimPath()}/evidence/since': (_) => answer.future},
    );
    await tapAndSettle(tester, find.widgetWithText(TextButton, 'Remove'));

    signInAnother(opened);
    await tester.pumpAndSettle();
    answer.complete(const FakeResponse(204));
    await tester.pumpAndSettle();

    expect(find.byType(ClaimScreen), findsNothing);
    expect(find.text('File removed'), findsNothing);
    expect(tester.takeException(), isNull);
  });
}
