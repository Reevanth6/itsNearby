import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/today/today_providers.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'claim_evidence_support.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';

// How an upload on SCR-MP-03 recovers (ST-054 m3b; architect m3b review): an attach that failed is
// tried again without sending the file again, an error no step reads still ends the run, and a
// form gone mid-run leaves the screen's buttons on.

void main() {
  testWidgets('only the attach failed: Try again attaches, the file is not sent again (S-51)', (
    tester,
  ) async {
    var attaches = 0;
    final opened = await openEvidence(
      tester,
      answers: {
        evidencePath(): (_) =>
            ++attaches == 1 ? const FakeResponse(500) : evidenceJson(id: 'evidence-2'),
        mediaPath: (_) => {'id': 'media-1', 'processingStatus': 'READY'},
      },
    );
    await fillForm(tester);
    await chooseFile(tester);
    expect(line('This file couldn\'t be uploaded. Try again.'), findsOneWidget);
    expect(opened.cache.forgotten, [picked]);

    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Try again'));

    expect(line('Added'), findsOneWidget);
    expect(opened.app.api.requestsTo(uploadsPath), hasLength(1));
    expect(opened.store.requests, hasLength(1));
    expect(opened.app.api.requestsTo(completePath), hasLength(1));
    expect(attaches, 2);
    expect(opened.cache.forgotten, [picked]);
  });

  testWidgets('an error no step reads ends the run: reported, the form usable again', (
    tester,
  ) async {
    final opened = await openEvidence(tester);
    // A copy the fake can't serve: its read throws an Error, not an Exception.
    opened.picker.next = '/cache/7c9e6679-7425-40de-944b-e07fc1f90ae7/Rent agreement Ravi.pdf';
    await fillForm(tester);

    await chooseFile(tester);

    expect(tester.takeException(), isNotNull);
    expect(line('This file couldn\'t be uploaded. Try again.'), findsOneWidget);
    expect(
      tester.widget<OutlinedButton>(find.widgetWithText(OutlinedButton, 'Choose a file')).onPressed,
      isNotNull,
    );
    expect(
      tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Send to our team')).onPressed,
      isNotNull,
    );
  });

  testWidgets('the claim moved on mid-upload: Withdraw is on again', (tester) async {
    final opened = await openEvidence(tester);
    opened.store.hold = Completer<void>();
    await fillForm(tester);
    await tester.tap(find.widgetWithText(OutlinedButton, 'Choose a file'));
    await runBriefly(tester);
    expect(find.textContaining('Uploading'), findsOneWidget);

    opened.app.api.answers[claimPath()] = (_) => claimDetailJson(status: 'IN_REVIEW');
    opened.app.container.invalidate(claimProvider('claim-1'));
    await tester.pumpAndSettle();

    expect(find.text('Send to our team'), findsNothing);
    expect(
      tester
          .widget<OutlinedButton>(find.widgetWithText(OutlinedButton, 'Withdraw claim'))
          .onPressed,
      isNotNull,
    );
    expect(opened.store.closedWithForce, isTrue);
    expect(tester.takeException(), isNull);
  });
}
