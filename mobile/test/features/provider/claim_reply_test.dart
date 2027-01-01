import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:itsnearby/features/provider/claim/claim_screen.dart';
import 'package:itsnearby/features/provider/claim/reply_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-03's "Send to our team" on an INFO_REQUESTED claim (ST-054 m3b; PO AC-m3.2; UX SCR-MP-03
// m3; design §9.8; API-40.22): the note the API requires and the files added since the request.

String respondPath() => '${claimPath()}/respond';

/// Requested on 19 December; one file from before it and one added since.
Map<String, Object?> requestedClaim() => claimDetailJson(
  status: 'INFO_REQUESTED',
  history: [
    {'status': 'SUBMITTED', 'at': '2026-12-18T04:30:00Z'},
    {'status': 'INFO_REQUESTED', 'at': '2026-12-19T11:33:00Z'},
  ],
  evidence: [
    evidenceJson(id: 'before', createdAt: '2026-12-18T04:10:00Z'),
    evidenceJson(id: 'since', createdAt: '2026-12-20T05:00:00Z'),
  ],
);

final _write = find.widgetWithText(FilledButton, 'Write your reply');
final _send = find.widgetWithText(FilledButton, 'Send to our team');
final _note = find.byType(TextField);

/// SCR-MP-03, then "Write your reply".
Future<TodayApp> _openReply(
  WidgetTester tester, {
  Map<String, Object?>? claim,
  Object? Function(RequestOptions request)? answer,
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
}) async {
  final app = await openClaimScreen(tester, claim: claim, answer: answer, answers: answers);
  await tester.tap(_write);
  await tester.pumpAndSettle();
  return app;
}

void main() {
  testWidgets('the reply sends the note and the files added since the request (AC-m3.2)', (
    tester,
  ) async {
    var status = 'INFO_REQUESTED';
    final app = await _openReply(
      tester,
      answer: (_) => status == 'INFO_REQUESTED' ? requestedClaim() : claimDetailJson(),
      answers: {
        respondPath(): (_) {
          status = 'IN_REVIEW';
          return claimDetailJson();
        },
      },
    );
    expect(find.text('Up to 1000 characters.'), findsOneWidget);

    await tester.enterText(_note, '  The bill with the shop name is added.  ');
    await tapAndSettle(tester, _send);

    final request = app.api.requestsTo(respondPath()).single;
    expect(request.data, {
      'note': 'The bill with the shop name is added.',
      'evidenceIds': ['since'],
    });
    expect(request.headers.containsKey('Idempotency-Key'), isFalse);
    expect(find.text('Sent'), findsOneWidget);
    expect(find.bySemanticsLabel('Status: Being reviewed'), findsOneWidget);
    expect(_send, findsNothing);
  });

  testWidgets('an empty or blank note is not sent: the API requires one', (tester) async {
    final app = await _openReply(tester, claim: requestedClaim());

    await tapAndSettle(tester, _send);
    expect(find.text('Write a reply.'), findsOneWidget);

    await tester.enterText(_note, '   ');
    await tapAndSettle(tester, _send);

    expect(find.text('Write a reply.'), findsOneWidget);
    expect(app.api.requestsTo(respondPath()), isEmpty);
  });

  testWidgets('the note stops at 1000 characters, with a counter', (tester) async {
    await _openReply(tester, claim: requestedClaim());

    await tester.enterText(_note, 'a' * 1005);
    await tester.pump();

    expect(tester.widget<TextField>(_note).controller!.text, hasLength(1000));
    expect(find.text('1000 of 1000 characters'), findsOneWidget);
    expect(find.bySemanticsLabel('1000 of 1000 characters'), findsOneWidget);
  });

  testWidgets('a claim answered or moved on elsewhere (422) is read again and says so', (
    tester,
  ) async {
    final app = await _openReply(
      tester,
      claim: requestedClaim(),
      answers: {
        respondPath(): (_) => const FakeResponse(422, {'code': 'invalid_state_transition'}),
      },
    );
    final readsBefore = claimReads(app);

    await tester.enterText(_note, 'Here it is.');
    await tapAndSettle(tester, _send);

    expect(find.text("This claim has changed. Here's the latest."), findsOneWidget);
    expect(claimReads(app), readsBefore + 1);
  });

  testWidgets('a lost answer says so, keeps the note and reads the claim again', (tester) async {
    final app = await _openReply(
      tester,
      claim: requestedClaim(),
      answers: {
        respondPath(): (request) =>
            throw DioException.connectionError(requestOptions: request, reason: 'offline'),
      },
    );
    final readsBefore = claimReads(app);

    await tester.enterText(_note, 'Here it is.');
    await tapAndSettle(tester, _send);

    expect(find.text("You're offline. Connect to the internet and try again."), findsOneWidget);
    expect(tester.widget<TextField>(_note).controller!.text, 'Here it is.');
    expect(claimReads(app), readsBefore + 1);
  });

  testWidgets('a refusal that is definite says why and reads nothing again', (tester) async {
    final app = await _openReply(
      tester,
      claim: requestedClaim(),
      answers: {
        respondPath(): (_) => const FakeResponse(404, {'code': 'not_found'}),
      },
    );
    final readsBefore = claimReads(app);

    await tester.enterText(_note, 'Here it is.');
    await tapAndSettle(tester, _send);

    expect(find.text("We can't find this page, or you don't have access to it."), findsOneWidget);
    expect(claimReads(app), readsBefore);
  });

  testWidgets('offline, the reply waits for a connection', (tester) async {
    final app = await _openReply(tester, claim: requestedClaim());

    app.container.read(apiReachProvider.notifier).unreachable();
    await tester.pumpAndSettle();

    expect(tester.widget<FilledButton>(_send).onPressed, isNull);
    expect(find.text('Needs a connection'), findsWidgets);
  });

  testWidgets('the reply button is full width and 48 dp tall (UX M1)', (tester) async {
    await _openReply(tester, claim: requestedClaim());

    expectFullWidthAction(tester, _send);
  });

  testWidgets('S-12: a file gone elsewhere (400) reads the claim again and keeps the note', (
    tester,
  ) async {
    final app = await _openReply(
      tester,
      claim: requestedClaim(),
      answers: {
        respondPath(): (_) => const FakeResponse(400, {'code': 'validation_failed'}),
      },
    );
    final readsBefore = claimReads(app);
    await tester.enterText(_note, 'Here it is.');
    await tapAndSettle(tester, _send);

    expect(find.text("This claim has changed. Here's the latest."), findsOneWidget);
    expect(claimReads(app), readsBefore + 1);
    expect(tester.widget<TextField>(_note).controller!.text, 'Here it is.');
  });

  testWidgets('the same refusal with no file in the reply says why as it came', (tester) async {
    await _openReply(
      tester,
      claim: claimDetailJson(status: 'INFO_REQUESTED'),
      answers: {
        respondPath(): (_) => const FakeResponse(400, {'code': 'validation_failed'}),
      },
    );
    await tester.enterText(_note, 'Here it is.');
    await tapAndSettle(tester, _send);

    expect(find.text('Something went wrong. Try again.'), findsOneWidget);
  });

  testWidgets('the note stays for a way back to the claim, until it is sent', (tester) async {
    await _openReply(
      tester,
      claim: requestedClaim(),
      answers: {respondPath(): (_) => requestedClaim()},
    );
    await tester.enterText(_note, 'Here it is.');
    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.byType(ReplyScreen), findsNothing);

    await tapAndSettle(tester, _write);
    expect(tester.widget<TextField>(_note).controller!.text, 'Here it is.');
    await tapAndSettle(tester, _send);
    expect(find.text('Sent'), findsOneWidget);

    await tapAndSettle(tester, _write);
    expect(tester.widget<TextField>(_note).controller!.text, isEmpty);
    expect(find.text('Sent'), findsNothing);
  });

  testWidgets('a reply whose lost answer had gone closes the page, and the claim tells', (
    tester,
  ) async {
    var hasGone = false;
    await _openReply(
      tester,
      answer: (_) => hasGone ? claimDetailJson() : requestedClaim(),
      answers: {
        respondPath(): (_) {
          hasGone = true;
          return const FakeResponse(503, {'code': 'unavailable'});
        },
      },
    );
    await tester.enterText(_note, 'Here it is.');
    await tapAndSettle(tester, _send);

    expect(find.byType(ReplyScreen), findsNothing);
    expect(find.text("This claim has changed. Here's the latest."), findsOneWidget);
    expect(find.bySemanticsLabel('Status: Being reviewed'), findsOneWidget);
  });

  testWidgets("while the claim can't be read after it, Send waits for Try again", (tester) async {
    var isDown = false;
    await _openReply(
      tester,
      answer: (_) => isDown ? const FakeResponse(503, {'code': 'unavailable'}) : requestedClaim(),
      answers: {
        respondPath(): (_) {
          isDown = true;
          return const FakeResponse(503, {'code': 'unavailable'});
        },
      },
    );
    await tester.enterText(_note, 'Here it is.');
    await tapAndSettle(tester, _send);

    expect(tester.widget<FilledButton>(_send).onPressed, isNull);
    expect(
      tester.getSemantics(find.text("We couldn't load this. Try again.").hitTestable()),
      isSemantics(isLiveRegion: true),
      reason: 'announced (UX N6)',
    );
    isDown = false;
    await tester.tap(find.text('Try again').hitTestable());
    await tester.pumpAndSettle();

    expect(tester.widget<FilledButton>(_send).onPressed, isNotNull);
    expect(tester.widget<TextField>(_note).controller!.text, 'Here it is.');
  });

  for (final (label, answer) in [
    ('sent', FakeResponse(200, claimDetailJson())),
    ('refused', const FakeResponse(503, {'code': 'unavailable'})),
    ('changed', const FakeResponse(422, {'code': 'invalid_state_transition'})),
  ]) {
    testWidgets('an answer after the reply was left ($label) changes nothing', (tester) async {
      final held = Completer<Object?>();
      final app = await _openReply(
        tester,
        claim: requestedClaim(),
        answers: {respondPath(): (_) => held.future},
      );
      await tester.enterText(_note, 'Here it is.');
      await tapAndSettle(tester, _send);
      await tester.pageBack();
      await tester.pumpAndSettle();
      final reads = claimReads(app);
      held.complete(answer);
      await tester.pumpAndSettle();

      expect(find.byType(ClaimScreen), findsOneWidget);
      expect(claimReads(app), reads);
      expect(tester.takeException(), isNull);
    });
  }
}
