import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
import 'package:material_ui/material_ui.dart';

import 'claim_evidence_support.dart';

// An upload on SCR-MP-03 when another account signs in (ST-054 m3b; security S-18, S-9): the
// run stops and the copy kept for Try again goes, so nothing of one account is sent as another.

void main() {
  // Not awaited: the sign-in runs on the test's fake clock, which only pumping moves.
  void signInAnother(EvidenceApp opened) {
    opened.app.api.userId = 'user-2';
    unawaited(
      opened.app.container.read(sessionProvider.notifier).verifyCode('challenge-1', '123456'),
    );
  }

  testWidgets('another account signed in while the file is sent: the send stops', (tester) async {
    final opened = await openEvidence(tester);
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
}
