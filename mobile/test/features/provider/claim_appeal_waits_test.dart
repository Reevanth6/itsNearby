import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'claim_appeal_support.dart';
import 'claim_evidence_support.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';

// ST-093 W-UX8, security S-7, S-8: an appeal waits for each upload and removal, and for the claim
// read that shows it, so it never goes without a file or names one that is gone.

const filesBusy = "Your files are being updated. You can send once that's done.";

/// A tap whose request is held: no settling, as the progress never ends.
Future<void> tapBriefly(WidgetTester tester, Finder target) async {
  await tester.ensureVisible(target);
  await tester.pump();
  await tester.tap(target);
  await runBriefly(tester);
}

Future<void> chooseBriefly(WidgetTester tester) =>
    tapBriefly(tester, find.widgetWithText(OutlinedButton, 'Choose a file'));

void main() {
  testWidgets('W-UX8: the appeal waits for a file on its way, until the claim shows it', (
    tester,
  ) async {
    final attached = Completer<Object?>();
    final read = Completer<Object?>();
    var isAttached = false;
    await openEvidence(
      tester,
      answer: (_) => isAttached ? read.future : decided([before('old')]),
      answers: {
        evidencePath(): (_) async {
          final answer = await attached.future;
          isAttached = true;
          return answer;
        },
      },
    );
    await fillForm(tester);
    await chooseBriefly(tester);
    await showAppealButton(tester);
    expect(isOn(tester, writeAppeal), isFalse, reason: 'the file is on its way');

    attached.complete(evidenceJson(id: 'new'));
    await runBriefly(tester);
    await showAppealButton(tester);
    expect(isOn(tester, writeAppeal), isFalse, reason: 'the claim read does not show it yet');

    read.complete(decided([before('old'), after('new')]));
    await tester.pumpAndSettle();
    await openForm(tester);
    expect(find.text('1 new file goes with your appeal.'), findsOneWidget);
  });

  testWidgets('a second file cancelled during that read does not let the appeal go early', (
    tester,
  ) async {
    final read = Completer<Object?>();
    final secondTicket = Completer<Object?>();
    var isAttached = false;
    await openEvidence(
      tester,
      answer: (_) => isAttached ? read.future : decided([]),
      answers: {
        uploadsPath: (_) => isAttached ? secondTicket.future : ticketJson(),
        evidencePath(): (_) {
          isAttached = true;
          return evidenceJson(id: 'new');
        },
      },
    );
    await fillForm(tester);
    await chooseBriefly(tester);
    expect(isAttached, isTrue);
    await scrollToTop(tester);
    await fillForm(tester);
    await chooseBriefly(tester);
    final cancel = find.widgetWithText(TextButton, 'Cancel');
    await tester.scrollUntilVisible(cancel, 200, scrollable: find.byType(Scrollable).first);
    await tester.tap(cancel);
    await runBriefly(tester);
    await showAppealButton(tester);
    expect(isOn(tester, writeAppeal), isFalse, reason: 'the first file is not shown yet');

    read.complete(decided([after('new')]));
    secondTicket.complete(ticketJson());
    await tester.pumpAndSettle();
    await showAppealButton(tester);
    expect(isOn(tester, writeAppeal), isTrue);
  });

  testWidgets('leaving while the claim is read again after an upload changes nothing', (
    tester,
  ) async {
    final read = Completer<Object?>();
    var isAttached = false;
    final (:app, picker: _, store: _, cache: _) = await openEvidence(
      tester,
      answer: (_) => isAttached ? read.future : decided([]),
      answers: {
        evidencePath(): (_) {
          isAttached = true;
          return evidenceJson(id: 'new');
        },
      },
    );
    await fillForm(tester);
    await chooseBriefly(tester);
    expect(isAttached, isTrue);
    leaveToToday(tester);
    await tester.pumpAndSettle();
    read.complete(decided([after('new')]));
    await tester.pumpAndSettle();

    expect(tester.takeException(), isNull);
    expect(app.api.requestsTo(appealsPath()), isEmpty);
  });

  testWidgets('the appeal waits for a removal too', (tester) async {
    final removed = Completer<Object?>();
    await openEvidence(
      tester,
      answer: (_) => decided([after('new')]),
      answers: {'${evidencePath()}/new': (_) => removed.future},
    );
    final remove = find.widgetWithText(TextButton, 'Remove');
    await tester.scrollUntilVisible(remove, 200, scrollable: find.byType(Scrollable).first);
    await tester.tap(remove);
    await runBriefly(tester);
    await tester.scrollUntilVisible(writeAppeal, -200, scrollable: find.byType(Scrollable).first);
    expect(isOn(tester, writeAppeal), isFalse);

    removed.complete(const FakeResponse(204, null));
    await tester.pumpAndSettle();
    expect(isOn(tester, writeAppeal), isTrue);
  });

  for (final (label, end) in [
    (
      'a cancel',
      () => throw DioException.requestCancelled(
        requestOptions: RequestOptions(),
        reason: 'cancelled',
      ),
    ),
    (
      'a lost answer',
      () => throw DioException.connectionError(requestOptions: RequestOptions(), reason: 'lost'),
    ),
  ]) {
    testWidgets('S-7: $label during the attach reads the claim before the appeal can go', (
      tester,
    ) async {
      final attach = Completer<void>();
      final read = Completer<Object?>();
      var isAttached = false;
      await openEvidence(
        tester,
        answer: (_) => isAttached ? read.future : decided([]),
        answers: {
          evidencePath(): (_) async {
            isAttached = true;
            await attach.future;
            return end();
          },
        },
      );
      await fillForm(tester);
      await chooseBriefly(tester);
      expect(isAttached, isTrue);
      if (label == 'a cancel') await tapBriefly(tester, find.widgetWithText(TextButton, 'Cancel'));
      attach.complete();
      await runBriefly(tester);
      expect(isOn(tester, writeAppeal), isFalse);

      read.complete(decided([after('new')]));
      await tester.pumpAndSettle();
      await openForm(tester);
      expect(find.text('1 new file goes with your appeal.'), findsOneWidget);
    });
  }

  testWidgets('S-8: an upload goes on however far the page is scrolled', (tester) async {
    final attached = Completer<Object?>();
    await openEvidence(
      tester,
      answer: (_) => decided([for (var i = 0; i < 40; i++) before('old-$i')]),
      answers: {evidencePath(): (_) => attached.future},
    );
    await fillForm(tester);
    await chooseBriefly(tester);
    await tester.drag(find.byType(Scrollable).first, const Offset(0, -20000));
    await runBriefly(tester);
    await tester.drag(find.byType(Scrollable).first, const Offset(0, 20000));
    await runBriefly(tester);
    expect(isOn(tester, writeAppeal), isFalse, reason: 'the file is still on its way');

    attached.complete(evidenceJson(id: 'new'));
    await tester.pumpAndSettle();
    expect(find.text('Added'), findsWidgets);
    expect(isOn(tester, writeAppeal), isTrue);
  });

  testWidgets('a claim that can not be read again sends nothing until it is, and says so', (
    tester,
  ) async {
    var isDown = false;
    await openEvidence(
      tester,
      answer: (_) => isDown ? problem(503, 'unavailable') : decided([]),
      answers: {
        evidencePath(): (_) {
          isDown = true;
          return evidenceJson(id: 'new');
        },
      },
    );
    await fillForm(tester);
    await chooseFile(tester);
    expect(isOn(tester, writeAppeal), isFalse);

    isDown = false;
    await tapAndSettle(tester, find.widgetWithText(TextButton, 'Try again'));
    expect(isOn(tester, writeAppeal), isTrue);
    expect(find.widgetWithText(TextButton, 'Try again'), findsNothing);
  });

  testWidgets('why the button is off: the files, or only the connection when offline (A-UX5)', (
    tester,
  ) async {
    final attached = Completer<Object?>();
    final (:app, picker: _, store: _, cache: _) = await openEvidence(
      tester,
      answer: (_) => decided([]),
      answers: {evidencePath(): (_) => attached.future},
    );
    expect(find.text(filesBusy), findsNothing);
    await fillForm(tester);
    await chooseBriefly(tester);
    expect(find.text(filesBusy), findsOneWidget);
    goOffline(app);
    await runBriefly(tester);
    expect(find.text(filesBusy), findsNothing);
    expect(find.text('Needs a connection'), findsOneWidget);
    attached.complete(evidenceJson(id: 'new'));
    await tester.pumpAndSettle();
  });

  testWidgets(
    "the fifth file's Added is said although the form goes; a removal clears it (A-UX8)",
    (tester) async {
      final removed = Completer<Object?>();
      var files = 4;
      Completer<void>? held;
      await openEvidence(
        tester,
        answer: (_) => decided([before('old'), for (var i = 0; i < files; i++) after('n-$i')]),
        answers: {
          evidencePath(): (_) async {
            await held?.future;
            files = 5;
            return evidenceJson(id: 'n-4');
          },
          '${evidencePath()}/n-0': (_) => removed.future,
        },
      );
      await fillForm(tester, type: 'Shop and establishment registration');
      await chooseFile(tester);
      expect(find.text('5 of 5 new files'), findsOneWidget);
      expect(find.text('Added'), findsOneWidget);

      await tapBriefly(tester, find.widgetWithText(TextButton, 'Remove').first);
      expect(find.text('Added'), findsNothing);
      files = 4;
      removed.complete(const FakeResponse(204));
      await tester.pumpAndSettle();
      expect(find.text('File removed'), findsOneWidget);

      await fillForm(tester, type: 'Shop and establishment registration');
      held = Completer<void>();
      await chooseBriefly(tester);
      expect(find.text('File removed'), findsNothing);
      held.complete();
      await tester.pumpAndSettle();
      expect(find.text('File removed'), findsNothing);
      expect(find.text('Added'), findsOneWidget);
    },
  );
}
