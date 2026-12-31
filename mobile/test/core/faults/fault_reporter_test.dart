import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/faults/fault_words.dart';

import '../../support/faults.dart';

// ST-088 design §9.2, §9.3: one report, on a client of its own, that never throws.

final _stack = StackTrace.fromString('#0 a (package:itsnearby/core/session.dart:88)');

void main() {
  late ReporterHarness harness;
  setUp(() => harness = ReporterHarness());

  test('a report holds what helps and nothing else', () async {
    harness.reporter
      ..isSignedIn = true
      ..steps.called(
        '/v1/me/consents',
        status: 500,
        session: harness.reporter.steps.session,
        correlationId: correlationId,
      );
    harness.now = harness.now.add(const Duration(seconds: 3));

    harness.reporter.report(FaultKind.uncaught, StateError('No element'), _stack);

    expect(await harness.sent(), [
      {
        'platform': 'android',
        'kind': 'uncaught',
        'name': 'StateError',
        'problem': 'no-element',
        'route': 'home',
        'release': release,
        'androidVersion': 34,
        'frames': [
          {'file': 'core/session.dart', 'line': 88},
        ],
        'steps': [
          {'kind': 'call', 'what': '/v1/me/consents', 'status': 500, 'secondsBefore': 3},
        ],
        'correlationId': correlationId,
        'isSignedIn': true,
      },
    ]);
  });

  test('it goes to our API with no token, device id or cookie (M-10)', () async {
    harness.reporter.report(FaultKind.handled, StateError('x'), _stack);
    await harness.sent();

    final request = harness.api.requests.single;
    expect(
      (request.method, request.uri.toString()),
      ('POST', 'https://api.test/v1/events/client-error'),
    );
    expect(request.headers.keys.map((name) => name.toLowerCase()).toSet(), {
      'content-type',
      'content-length',
    });
    expect(request.headers[Headers.contentTypeHeader], 'application/json');
    expect(request.followRedirects, isFalse);
  });

  test('the same fault is told once a run, and 20 in all', () async {
    for (var time = 0; time < 2; time++) {
      harness.reporter.report(FaultKind.handled, StateError('x'), _stack);
    }
    harness.reporter.report(FaultKind.uncaught, StateError('x'), _stack);
    expect(await harness.sent(), hasLength(2));

    for (var line = 1; line <= 30; line++) {
      final stack = StackTrace.fromString('#0 a (package:itsnearby/main.dart:$line)');
      harness.reporter.report(FaultKind.handled, StateError('x'), stack);
    }
    expect(await harness.sent(), hasLength(20));
  });

  test("what isn't the app's fault isn't told, and nor is anything without a version", () async {
    harness.reporter.report(FaultKind.handled, ApiProblem.network, _stack);
    expect(await harness.sent(), isEmpty);

    final unanswered = ReporterHarness(androidVersion: Future.value());
    unanswered.reporter.report(FaultKind.handled, StateError('x'), _stack);
    expect(await unanswered.sent(), isEmpty);
  });

  test('a sending or an error that fails never throws, and prints only a type', () async {
    final printed = collectPrinted();
    harness.api.respond = (_) => throw StateError('ramesh');
    harness.reporter.report(FaultKind.handled, StateError('x'), _stack);
    await harness.sent();
    harness.reporter.report(FaultKind.handled, _Unprintable(), _stack);

    expect(await harness.sent(), hasLength(1));
    expect(printed, [
      'a fault report was not sent: DioException',
      'a fault was not reported: UnimplementedError',
    ]);
  });

  test('its own call is no step', () async {
    harness.reporter.report(FaultKind.handled, StateError('x'), _stack);
    await harness.sent();

    expect(harness.reporter.steps.toJson(), isEmpty);
  });
}

class _Unprintable extends TypeError {
  @override
  String toString() => throw UnimplementedError('ramesh');
}
