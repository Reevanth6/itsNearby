import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// Removing a file on SCR-MP-03 (ST-054 m3c; design §9.9; API-40.19b; the web's EvidenceSection):
// only a file added since the request, one at a time, with each ending in the screen.

String removePath([String evidenceId = 'since']) => '${claimPath()}/evidence/$evidenceId';

/// Requested on 19 December; one file from before it and one added since.
Map<String, Object?> requestedClaim({bool isSinceGone = false}) => claimDetailJson(
  status: 'INFO_REQUESTED',
  history: [
    {'status': 'SUBMITTED', 'at': '2026-12-18T04:30:00Z'},
    {'status': 'INFO_REQUESTED', 'at': '2026-12-19T11:33:00Z'},
  ],
  evidence: [
    evidenceJson(id: 'before', createdAt: '2026-12-18T04:10:00Z'),
    if (!isSinceGone)
      evidenceJson(id: 'since', evidenceType: 'UTILITY_BILL', createdAt: '2026-12-20T05:00:00Z'),
  ],
);

final _remove = find.widgetWithText(TextButton, 'Remove');
final _send = find.widgetWithText(FilledButton, 'Send to our team');
final _withdraw = find.widgetWithText(OutlinedButton, 'Withdraw claim');

/// SCR-MP-03 on a surface tall enough to build it whole: the files are below the forms.
Future<TodayApp> _open(
  WidgetTester tester, {
  Map<String, Object?>? claim,
  FutureOr<Object?> Function(RequestOptions request)? answer,
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
}) async {
  await tester.binding.setSurfaceSize(const Size(800, 4000));
  addTearDown(() => tester.binding.setSurfaceSize(null));
  return openClaimScreen(tester, claim: claim, answer: answer, answers: answers);
}

bool _isOn(WidgetTester tester, Finder button) =>
    tester.widget<ButtonStyleButton>(button).onPressed != null;

void main() {
  testWidgets('only a file added since the request can be removed; TalkBack names it', (
    tester,
  ) async {
    final handle = tester.ensureSemantics();
    await _open(tester, claim: requestedClaim());

    expect(_remove, findsOneWidget);
    expect(
      find.bySemanticsLabel("Remove Electricity or water bill with the shop's address"),
      findsOneWidget,
    );
    expect(tester.getSize(_remove).height, greaterThanOrEqualTo(48));
    handle.dispose();
  });

  testWidgets('a file our team deleted says why, is in no reply and has no Remove (DEC-128)', (
    tester,
  ) async {
    await _open(
      tester,
      claim: claimDetailJson(
        status: 'INFO_REQUESTED',
        history: [
          {'status': 'INFO_REQUESTED', 'at': '2026-12-19T11:33:00Z'},
        ],
        evidence: [
          evidenceJson(
            id: 'since',
            createdAt: '2026-12-20T05:00:00Z',
            deletedReason: 'SHOWS_AADHAAR',
          ),
        ],
      ),
    );

    expect(
      find.textContaining('Our team deleted this file because it showed an Aadhaar number.'),
      findsOneWidget,
    );
    expect(_remove, findsNothing);
    expect(find.textContaining('0 of 5'), findsOneWidget);
  });

  testWidgets('another status has no Remove, whatever its files (the web removes a draft\'s)', (
    tester,
  ) async {
    await _open(
      tester,
      claim: claimDetailJson(
        status: 'IN_REVIEW',
        evidence: [evidenceJson(id: 'since', createdAt: '2026-12-20T05:00:00Z')],
      ),
    );

    expect(_remove, findsNothing);
  });

  testWidgets('Remove sends the DELETE, says File removed, and reads the claim again', (
    tester,
  ) async {
    var isGone = false;
    final app = await _open(
      tester,
      answer: (_) => requestedClaim(isSinceGone: isGone),
      answers: {
        removePath(): (_) {
          isGone = true;
          return const FakeResponse(204);
        },
      },
    );
    final readsBefore = claimReads(app);

    await tapAndSettle(tester, _remove);

    expect(app.api.requestsTo(removePath()).single.method, 'DELETE');
    expect(find.text('File removed'), findsOneWidget);
    expect(claimReads(app), readsBefore + 1);
    expect(_remove, findsNothing);
  });

  testWidgets('after a removal, Send waits until the claim is read again (no file already gone)', (
    tester,
  ) async {
    final reRead = Completer<Object?>();
    var isGone = false;
    await _open(
      tester,
      answer: (_) => isGone ? reRead.future : requestedClaim(),
      answers: {
        removePath(): (_) {
          isGone = true;
          return const FakeResponse(204);
        },
      },
    );

    await tester.pumpAndSettle();
    await tester.tap(_remove);
    await tester.pump(const Duration(seconds: 1));
    await tester.pump(const Duration(seconds: 1));

    expect(find.text('File removed'), findsOneWidget);
    expect(_isOn(tester, _send), isFalse, reason: 'the claim still lists the file');
    expect(_isOn(tester, _withdraw), isFalse);
    reRead.complete(requestedClaim(isSinceGone: true));
    await tester.pumpAndSettle();
    expect(_isOn(tester, _send), isTrue);
    expect(_remove, findsNothing);
  });

  testWidgets('a re-read that fails after a removal holds the reply until Try again reads it', (
    tester,
  ) async {
    var isGone = false;
    var isDown = true;
    await _open(
      tester,
      answer: (_) => isGone && isDown
          ? const FakeResponse(500, {'code': 'internal'})
          : requestedClaim(isSinceGone: isGone),
      answers: {
        removePath(): (_) {
          isGone = true;
          return const FakeResponse(204);
        },
      },
    );

    await tapAndSettle(tester, _remove);

    expect(tester.takeException(), isNull);
    expect(find.text('File removed'), findsOneWidget);
    expect(find.textContaining('went wrong'), findsNothing, reason: 'the removal itself was fine');
    expect(_isOn(tester, _send), isFalse, reason: 'it would name a file that is gone');

    isDown = false;
    await tapAndSettle(tester, find.widgetWithText(TextButton, 'Try again'));
    expect(_isOn(tester, _send), isTrue);
    expect(_remove, findsNothing);
  });

  testWidgets('a file the team has seen (409) says so under it and reads nothing again', (
    tester,
  ) async {
    final app = await _open(
      tester,
      claim: requestedClaim(),
      answers: {
        removePath(): (_) => const FakeResponse(409, {'code': 'conflict'}),
      },
    );
    final readsBefore = claimReads(app);

    await tapAndSettle(tester, _remove);

    expect(
      find.text("This file can't be removed now – our team has already seen it."),
      findsOneWidget,
    );
    expect(claimReads(app), readsBefore);
    expect(_isOn(tester, _remove), isTrue, reason: 'it can be tried again');
  });

  testWidgets('a claim that moved on (422) says so and is read again', (tester) async {
    final app = await _open(
      tester,
      claim: requestedClaim(),
      answers: {
        removePath(): (_) => const FakeResponse(422, {'code': 'invalid_state_transition'}),
      },
    );
    final readsBefore = claimReads(app);

    await tapAndSettle(tester, _remove);

    expect(find.text("This claim has changed. Here's the latest."), findsOneWidget);
    expect(claimReads(app), readsBefore + 1);
  });

  testWidgets('after a 422, Send waits too until the claim is read again', (tester) async {
    final reRead = Completer<Object?>();
    var isRefused = false;
    await _open(
      tester,
      answer: (_) => isRefused ? reRead.future : requestedClaim(),
      answers: {
        removePath(): (_) {
          isRefused = true;
          return const FakeResponse(422, {'code': 'invalid_state_transition'});
        },
      },
    );

    await tester.pumpAndSettle();
    await tester.tap(_remove);
    await tester.pump(const Duration(seconds: 1));
    await tester.pump(const Duration(seconds: 1));

    expect(find.text("This claim has changed. Here's the latest."), findsOneWidget);
    expect(_isOn(tester, _send), isFalse);
    reRead.complete(requestedClaim());
    await tester.pumpAndSettle();
    expect(_isOn(tester, _send), isTrue);
  });

  testWidgets('a lost answer says so and reads the claim again: a file that went goes', (
    tester,
  ) async {
    final app = await _open(
      tester,
      claim: requestedClaim(),
      answers: {
        removePath(): (request) =>
            throw DioException.connectionError(requestOptions: request, reason: 'offline'),
      },
    );
    final readsBefore = claimReads(app);

    await tapAndSettle(tester, _remove);

    expect(find.text("You're offline. Connect to the internet and try again."), findsOneWidget);
    expect(find.text('File removed'), findsNothing);
    expect(claimReads(app), readsBefore + 1);
  });

  testWidgets('a line coming in above the list mid-removal keeps its state (S-24)', (tester) async {
    final answer = Completer<Object?>();
    final app = await _open(
      tester,
      claim: requestedClaim(),
      answers: {removePath(): (_) => answer.future},
    );
    final reach = app.container.read(apiReachProvider.notifier);
    await tester.tap(_remove);
    await tester.pump();

    // Offline mid-removal: "Needs a connection" comes in above the list.
    reach.unreachable();
    await tester.pump();
    expect(find.text('Needs a connection'), findsWidgets);
    answer.complete(const FakeResponse(409, {'code': 'conflict'}));
    await tester.pumpAndSettle();
    reach.answered(null);
    await tester.pumpAndSettle();

    expect(
      find.text("This file can't be removed now – our team has already seen it."),
      findsOneWidget,
    );
    expect(_isOn(tester, _send), isTrue);
    expect(_isOn(tester, _withdraw), isTrue);
  });

  testWidgets('while a file is removed, Send, Withdraw and Remove wait for it', (tester) async {
    final answer = Completer<Object?>();
    await _open(tester, claim: requestedClaim(), answers: {removePath(): (_) => answer.future});

    await tester.tap(_remove);
    await tester.pump();

    expect(_isOn(tester, _send), isFalse);
    expect(_isOn(tester, _withdraw), isFalse);
    expect(_isOn(tester, _remove), isFalse);

    answer.complete(const FakeResponse(409, {'code': 'conflict'}));
    await tester.pumpAndSettle();
    expect(_isOn(tester, _send), isTrue);
    expect(_isOn(tester, _withdraw), isTrue);
  });

  testWidgets('while a withdrawal is on its way, Remove waits for it', (tester) async {
    final answer = Completer<Object?>();
    await _open(tester, claim: requestedClaim(), answers: {withdrawPath(): (_) => answer.future});

    await tapAndSettle(tester, _withdraw);
    await tester.tap(find.widgetWithText(TextButton, 'Withdraw'));
    await tester.pump();
    await tester.pump();

    expect(_isOn(tester, _remove), isFalse);
    answer.complete(const FakeResponse(422, {'code': 'invalid_state_transition'}));
    await tester.pumpAndSettle();
  });

  testWidgets('offline, Remove waits for a connection', (tester) async {
    final app = await _open(tester, claim: requestedClaim());

    app.container.read(apiReachProvider.notifier).unreachable();
    await tester.pump();

    expect(_isOn(tester, _remove), isFalse);
  });

  testWidgets('a removal that ends after the screen closed changes nothing', (tester) async {
    final answer = Completer<Object?>();
    await _open(tester, claim: requestedClaim(), answers: {removePath(): (_) => answer.future});
    await tester.tap(_remove);
    await tester.pump();

    await tester.pageBack();
    await tester.pumpAndSettle();
    answer.complete(const FakeResponse(204));
    await tester.pumpAndSettle();

    expect(_remove, findsNothing);
    expect(tester.takeException(), isNull);
  });
}
