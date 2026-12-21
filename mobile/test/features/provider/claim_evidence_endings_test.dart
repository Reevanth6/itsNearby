import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:itsnearby/core/provider/evidence_chain.dart';
import 'package:itsnearby/features/provider/claim/add_evidence.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'claim_evidence_support.dart';
import 'claim_test_support.dart';

// How an upload on SCR-MP-03 ends (ST-054 m3b; design §9.8; security S-9, S-51; ST-053 §28.5):
// Try again, Refresh, Cancel, leaving the screen, a claim that changed, offline, and each line.

void main() {
  testWidgets('a lost connection keeps the copy; Try again sends it with the same key (S-51)', (
    tester,
  ) async {
    final opened = await openEvidence(tester);
    opened.store.failure = DioExceptionType.connectionError;
    await fillForm(tester);

    await chooseFile(tester);
    expect(line('Connection lost. Try again.'), findsOneWidget);
    expect(opened.cache.forgotten, isEmpty);

    opened.store.failure = null;
    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Try again'));

    final keys = keysSentTo(opened.app, uploadsPath);
    expect(keys, hasLength(2));
    expect(keys.first, keys.last);
    expect(opened.store.requests, hasLength(2));
    expect(line('Added'), findsOneWidget);
    expect(opened.cache.forgotten, [picked]);
  });

  testWidgets('a copy kept for Try again goes when the screen does (S-9)', (tester) async {
    final opened = await openEvidence(tester);
    opened.store.failure = DioExceptionType.connectionError;
    await fillForm(tester);
    await chooseFile(tester);
    expect(opened.cache.forgotten, isEmpty);

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(opened.cache.forgotten, [picked]);
  });

  testWidgets('a new pick replaces the kept copy, which goes', (tester) async {
    final opened = await openEvidence(
      tester,
      answers: {uploadsPath: (_) => const FakeResponse(500)},
    );
    await fillForm(tester);
    await chooseFile(tester);
    expect(line('This file couldn\'t be uploaded. Try again.'), findsOneWidget);
    expect(opened.cache.forgotten, isEmpty);

    await chooseFile(tester);

    expect(opened.cache.forgotten, [picked]);
  });

  testWidgets('a scan past 2 minutes says so; Refresh checks again, then attaches (A8)', (
    tester,
  ) async {
    var isReady = false;
    final opened = await openEvidence(
      tester,
      answers: {
        completePath: (_) => {'id': 'media-1', 'processingStatus': 'UPLOADED'},
        mediaPath: (_) => {'id': 'media-1', 'processingStatus': isReady ? 'READY' : 'UPLOADED'},
      },
    );
    await fillForm(tester);
    await tester.tap(find.widgetWithText(OutlinedButton, 'Choose a file'));
    await runBriefly(tester);
    expect(line('Checking the file…'), findsOneWidget);

    for (var second = 0; second < 125; second++) {
      await tester.pump(const Duration(seconds: 1));
    }
    await tester.pumpAndSettle();
    expect(line('Still checking this file. Refresh in a minute.'), findsOneWidget);
    // The file is in the store: the copy goes.
    expect(opened.cache.forgotten, [picked]);

    isReady = true;
    await tester.tap(find.widgetWithText(OutlinedButton, 'Refresh'));
    await tester.pump();
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();

    expect(line('Added'), findsOneWidget);
    expect(opened.app.api.requestsTo(evidencePath()), hasLength(1));
  });

  testWidgets('the run says "Preparing…" while the copy is read', (tester) async {
    final opened = await openEvidence(tester);
    opened.cache.readHold = Completer<void>();
    await fillForm(tester);
    await tester.tap(find.widgetWithText(OutlinedButton, 'Choose a file'));
    await runBriefly(tester);

    expect(line('Preparing…'), findsOneWidget);

    opened.cache.readHold!.complete();
    await tester.pumpAndSettle();
    expect(line('Added'), findsOneWidget);
  });

  testWidgets('Cancel stops the upload on its way, and the copy goes', (tester) async {
    final opened = await openEvidence(tester);
    opened.store.hold = Completer<void>();
    await fillForm(tester);
    await tester.tap(find.widgetWithText(OutlinedButton, 'Choose a file'));
    await runBriefly(tester);
    expect(find.textContaining('Uploading'), findsOneWidget);
    expect(
      tester
          .widget<OutlinedButton>(find.widgetWithText(OutlinedButton, 'Withdraw claim'))
          .onPressed,
      isNull,
    );
    expect(
      tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Send to our team')).onPressed,
      isNull,
    );

    await tester.tap(find.widgetWithText(TextButton, 'Cancel'));
    await tester.pumpAndSettle();

    expect(line('Upload cancelled.'), findsOneWidget);
    expect(opened.cache.forgotten, [picked]);
    expect(opened.app.api.requestsTo(completePath), isEmpty);
    expect(
      tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Send to our team')).onPressed,
      isNotNull,
    );
  });

  testWidgets('leaving the screen mid-upload stops it and deletes the copy (CS-42, S-9)', (
    tester,
  ) async {
    final opened = await openEvidence(tester);
    opened.store.hold = Completer<void>();
    await fillForm(tester);
    await tester.tap(find.widgetWithText(OutlinedButton, 'Choose a file'));
    await runBriefly(tester);

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(opened.cache.forgotten, [picked]);
    expect(opened.app.api.requestsTo(completePath), isEmpty);
    expect(opened.app.api.requestsTo(evidencePath()), isEmpty);
  });

  testWidgets('a claim that changed under the upload is read again and says so (§27.3)', (
    tester,
  ) async {
    final opened = await openEvidence(
      tester,
      answers: {
        evidencePath(): (_) => const FakeResponse(409, {'code': 'conflict'}),
      },
    );
    final readsBefore = claimReads(opened.app);
    await fillForm(tester);

    await chooseFile(tester);

    expect(line("This claim has changed. Here's the latest."), findsOneWidget);
    expect(claimReads(opened.app), readsBefore + 1);
    expect(opened.cache.forgotten, [picked]);
  });

  testWidgets('offline, nothing can be picked', (tester) async {
    final opened = await openEvidence(tester);
    opened.app.container.read(apiReachProvider.notifier).unreachable();
    await tester.pumpAndSettle();

    expect(
      tester.widget<OutlinedButton>(find.widgetWithText(OutlinedButton, 'Choose a file')).onPressed,
      isNull,
    );
  });

  test('each ending has its line; a sign-out has none', () async {
    final strings = await AppLocalizations.delegate.load(const Locale('en'));

    expect(
      {
        for (final problem in UploadProblem.values)
          problem: uploadEndText(strings, UploadRefused(problem)),
      },
      {
        UploadProblem.tooBig: 'The file is bigger than 10 MB.',
        UploadProblem.wrongType: 'Only PDF, JPG or PNG files.',
        UploadProblem.wrongTypePhoto: 'Use a JPG or PNG photo.',
        UploadProblem.dailyLimit:
            "You've uploaded the most files allowed today (20). Try again tomorrow.",
        UploadProblem.blocked: "This file couldn't be used. Choose another file.",
        UploadProblem.connectionLost: 'Connection lost. Try again.',
        UploadProblem.failed: "This file couldn't be uploaded. Try again.",
      },
    );
    expect(uploadEndText(strings, const UploadSignedOut()), '');
    expect(
      uploadEndText(strings, const UploadStillChecking('media-1')),
      contains('Still checking'),
    );
  });
}
