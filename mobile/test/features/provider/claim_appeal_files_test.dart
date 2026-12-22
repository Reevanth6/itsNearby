import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/claim/add_evidence.dart';
import 'package:itsnearby/features/provider/claim/appeal_screen.dart';
import 'package:itsnearby/features/provider/today/today_providers.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'claim_appeal_support.dart';
import 'claim_evidence_support.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';

// ST-093 slice a (design §6, DEC-066): a rejected claim takes new files while it can be appealed,
// the appeal sends them, and each reply or appeal counts its own 5.

void main() {
  testWidgets('a rejection that can be appealed takes files, counting only the new ones', (
    tester,
  ) async {
    await openEvidence(tester, answer: (_) => decided([before('old'), after('new')]));

    expect(find.byType(AddEvidence), findsOneWidget);
    expect(
      find.text(
        'You can add up to 5 new files to send with your appeal. You can also appeal without them.',
      ),
      findsOneWidget,
    );
    expect(find.text('1 of 5 new files'), findsOneWidget);
    await tester.scrollUntilVisible(
      find.text('New · Added'),
      200,
      scrollable: find.byType(Scrollable).first,
    );
    expect(find.text('Not accepted'), findsOneWidget, reason: 'the old file is not called new');
    expect(find.widgetWithText(TextButton, 'Remove'), findsOneWidget);
  });

  testWidgets('at 5 new files the form goes, whatever the claim held before', (tester) async {
    await openEvidence(
      tester,
      answer: (_) => decided([
        before('old'),
        for (final id in ['1', '2', '3', '4', '5']) after(id),
      ]),
    );

    expect(find.text('5 of 5 new files'), findsOneWidget);
    expect(
      find.text(
        'An appeal holds at most 5 new files. '
        'To add another, remove one under “Your documents” below.',
      ),
      findsOneWidget,
    );
    expect(find.text('What is this file?'), findsNothing);
  });

  testWidgets("a claim holding 5 files still takes a reply's (DEC-066 item 4)", (tester) async {
    await openEvidence(
      tester,
      answer: (_) => decided(status: 'INFO_REQUESTED', [
        for (final id in ['1', '2', '3', '4', '5']) before(id),
        after('new'),
      ]),
    );

    expect(
      find.text('Add any files our team asked for. You can add up to 5 new files.'),
      findsOneWidget,
    );
    expect(find.text('1 of 5 new files'), findsOneWidget);
    expect(find.text('What is this file?'), findsOneWidget);
  });

  testWidgets('a rejection that is final shows its files and takes none', (tester) async {
    await openEvidence(tester, answer: (_) => decided([after('late')], isAppealable: false));

    expect(find.byType(AddEvidence), findsNothing);
    expect(writeAppeal, findsNothing);
    expect(find.text('Added'), findsOneWidget);
    expect(find.widgetWithText(TextButton, 'Remove'), findsNothing);
  });

  testWidgets('a claim that takes no files says none are kept, not "yet"', (tester) async {
    await openEvidence(tester, answer: (_) => decided([], isAppealable: false));

    expect(find.text('No files are kept with this claim.'), findsOneWidget);
    expect(find.text('No files added yet.'), findsNothing);
  });

  for (final (files, text) in [
    (0, 'No new files go with your appeal.'),
    (1, '1 new file goes with your appeal.'),
    (2, '2 new files go with your appeal.'),
  ]) {
    testWidgets('the appeal says how many files go: $files', (tester) async {
      await openEvidence(
        tester,
        answer: (_) => decided([before('old'), for (var i = 0; i < files; i++) after('new-$i')]),
      );
      await openForm(tester);

      expect(find.text(text), findsOneWidget);
      expect(
        find.text("To add or remove files, go back to the claim. What you've written stays."),
        findsOneWidget,
      );
    });
  }

  testWidgets('the appeal sends the new files, sorted', (tester) async {
    final (:app, picker: _, store: _, cache: _) = await openEvidence(
      tester,
      answer: (_) => decided([after('b'), before('old'), after('a')]),
      answers: {appealsPath(): (_) => FakeResponse(201, claimDetailJson(status: 'APPEALED'))},
    );
    await openForm(tester);
    await tester.enterText(find.byType(TextField), appealReason);
    await send(tester);

    expect(idsSent(app), [
      ['a', 'b'],
    ]);
    expect(find.text('Sent'), findsOneWidget);
  });

  testWidgets('a file gone elsewhere: the claim is read again, the reason and a new key stay', (
    tester,
  ) async {
    var evidence = [after('gone'), after('kept')];
    var answers = 0;
    final (:app, picker: _, store: _, cache: _) = await openEvidence(
      tester,
      answer: (_) => decided(evidence),
      answers: {
        appealsPath(): (_) {
          answers++;
          if (answers == 1) return problem(503, 'unavailable');
          if (answers > 2) return FakeResponse(201, claimDetailJson(status: 'APPEALED'));
          evidence = [after('kept')];
          return problem(400, 'validation_failed');
        },
      },
    );
    await openForm(tester);
    await tester.enterText(find.byType(TextField), appealReason);
    await send(tester); // lost
    await send(tester); // refused: one of its files is gone

    expect(find.text("This claim has changed. Here's the latest."), findsOneWidget);
    expect(find.text('1 new file goes with your appeal.'), findsOneWidget);
    expect(find.text(appealReason), findsOneWidget);
    await send(tester);

    expect(idsSent(app), [
      ['gone', 'kept'],
      ['gone', 'kept'],
      ['kept'],
    ]);
    final keys = keysSentTo(app, appealsPath());
    expect(keys[1], keys[0], reason: 'the same reason and files are the same attempt');
    expect(keys[2], isNot(keys[0]));
    expect(find.byType(AppealScreen), findsNothing);
  });

  testWidgets('S-68: after a lost answer, other files with the same reason are a new attempt', (
    tester,
  ) async {
    var evidence = [after('a')];
    final (:app, picker: _, store: _, cache: _) = await openEvidence(
      tester,
      answer: (_) => decided(evidence),
      answers: {appealsPath(): (_) => problem(503, 'unavailable')},
    );
    await openForm(tester);
    await tester.enterText(find.byType(TextField), appealReason);
    await send(tester);
    evidence = [after('a'), after('b')];
    app.container.invalidate(claimProvider('claim-1'));
    await tester.pumpAndSettle();
    await send(tester);

    final keys = keysSentTo(app, appealsPath());
    expect(idsSent(app).last, ['a', 'b']);
    expect(keys[1], isNot(keys[0]));
  });

  testWidgets('a claim that then can not be read holds the appeal until Try again reads it', (
    tester,
  ) async {
    var isDown = false;
    var evidence = [after('gone')];
    final (:app, picker: _, store: _, cache: _) = await openEvidence(
      tester,
      answer: (_) => isDown ? problem(503, 'unavailable') : decided(evidence),
      answers: {
        appealsPath(): (_) {
          isDown = true;
          evidence = [];
          return problem(400, 'validation_failed');
        },
      },
    );
    await openForm(tester);
    await tester.enterText(find.byType(TextField), appealReason);
    await send(tester);

    expect(isOn(tester, sendAppeal), isFalse, reason: 'it would name the file that is gone');
    expect(find.text(appealReason), findsOneWidget);
    expect(find.text("This claim has changed. Here's the latest."), findsNothing);

    isDown = false;
    await tester.tap(find.widgetWithText(TextButton, 'Try again').hitTestable());
    await tester.pumpAndSettle();
    expect(find.text('No new files go with your appeal.'), findsOneWidget);
    expect(isOn(tester, sendAppeal), isTrue);
    expect(idsSent(app), [
      ['gone'],
    ]);
  });

  testWidgets('leaving the appeal while the claim is read again changes nothing', (tester) async {
    final held = Completer<Object?>();
    var isHeld = false;
    await openEvidence(
      tester,
      answer: (_) => isHeld ? held.future : decided([after('a')]),
      answers: {
        appealsPath(): (_) {
          isHeld = true;
          return problem(400, 'validation_failed');
        },
      },
    );
    await openForm(tester);
    await tester.enterText(find.byType(TextField), appealReason);
    await send(tester);
    await tester.pageBack();
    await tester.pumpAndSettle();
    held.complete(problem(503, 'unavailable'));
    await tester.pumpAndSettle();

    expect(find.byType(AppealScreen), findsNothing);
    expect(tester.takeException(), isNull);
  });
}
