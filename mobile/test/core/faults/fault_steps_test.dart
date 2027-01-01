import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/faults/fault_steps.dart';
import 'package:itsnearby/core/faults/fault_words.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/faults.dart';
import '../../support/test_app.dart';

// ST-088 design §9.3: what happened before a fault, by names and templates only.

const _branch = '018f3c1a-aaaa-7bbb-8ccc-000000000001';

void main() {
  var now = DateTime.utc(2027, 1, 15, 6, 30);
  late FaultSteps steps;
  setUp(() {
    now = DateTime.utc(2027, 1, 15, 6, 30);
    steps = FaultSteps(() => now);
  });

  void call(String path, {int status = 200, String? id, int? session}) =>
      steps.called(path, status: status, session: session ?? steps.session, correlationId: id);

  test('the last ten, each with how long before', () {
    for (var count = 0; count < 9; count++) {
      call('/v1/categories');
    }
    now = now.add(const Duration(seconds: 5));
    call('/v1/branches/$_branch', status: 503);
    call('/v1/search');
    now = now.add(const Duration(days: 2));

    final told = steps.toJson();

    expect(told, hasLength(10));
    expect(told[8], {
      'kind': 'call',
      'what': '/v1/branches/{id}',
      'status': 503,
      'secondsBefore': 86400,
    });
    expect(told.last['what'], '/v1/search');
  });

  test('a clock that went back gives no negative time', () {
    call('/v1/search');
    now = now.subtract(const Duration(hours: 1));

    expect(steps.toJson().single['secondsBefore'], 0);
  });

  test('a call is one of our templates, by position, or unknown', () {
    expect(callTemplateOf('/v1/media/uploads'), '/v1/media/uploads');
    expect(callTemplateOf('/v1/media/uploads/complete'), '/v1/media/{id}/complete');
    expect(callTemplateOf('/v1/offers/search'), '/v1/offers/{id}');
    expect(callTemplateOf('/v1/search?q=ramesh'), '/v1/search');
    expect(callTemplateOf('/v1/ramesh/98450'), 'unknown');
    expect(callTemplateOf('https://store.test/evidence?X-Amz-Signature=x'), 'unknown');
  });

  test("a failed call's id is told for a minute, and only our own failure's", () {
    call('/v1/search', status: 404, id: correlationId);
    expect(steps.recentFailedCall, isNull);
    call('/v1/search', status: 500, id: 'ramesh 98450');
    expect(steps.recentFailedCall, isNull);
    call('/v1/search', status: 500);
    expect(steps.recentFailedCall, isNull);

    call('/v1/search', status: 500, id: correlationId);
    now = now.add(const Duration(seconds: 60));
    expect(steps.recentFailedCall, correlationId);
    now = now.add(const Duration(seconds: 1));
    expect(steps.recentFailedCall, isNull);
  });

  test('forgetting takes the steps, the failed call, and what is still under way (M-5)', () {
    final before = steps.session;
    call('/v1/search', status: 500, id: correlationId);

    steps.forget();
    call('/v1/provider/claims/$_branch', status: 500, id: correlationId, session: before);

    expect(steps.toJson(), isEmpty);
    expect(steps.recentFailedCall, isNull);
  });

  group('the page on top', () {
    late GlobalKey<NavigatorState> navigator;

    Future<void> open(WidgetTester tester) async {
      navigator = GlobalKey();
      await tester.pumpWidget(
        MaterialApp(
          navigatorKey: navigator,
          navigatorObservers: [FaultPageObserver(steps)],
          home: const SizedBox.shrink(),
        ),
      );
    }

    Future<void> push(WidgetTester tester, String? name) async {
      unawaited(
        navigator.currentState!.push(
          MaterialPageRoute<void>(
            settings: RouteSettings(name: name),
            builder: (_) => const SizedBox.shrink(),
          ),
        ),
      );
      await tester.pumpAndSettle();
    }

    List<Object?> pages() => [for (final step in steps.toJson()) step['what']];

    testWidgets('is the screen, forward and back', (tester) async {
      await open(tester);
      expect(steps.screen, 'home');
      await push(tester, AppScreens.results);
      await push(tester, AppScreens.business);
      expect(steps.screen, 'business');

      navigator.currentState!.popUntil((route) => route.isFirst);
      await tester.pumpAndSettle();

      expect(steps.screen, 'home');
      // The pages popped on the way were on top for a moment too.
      expect(pages(), ['home', 'results', 'business', 'results', 'home']);
    });

    testWidgets('stays the screen under a dialog, and is no step when it closes', (tester) async {
      await open(tester);
      await push(tester, AppScreens.results);
      unawaited(
        showDialog<void>(
          context: navigator.currentContext!,
          builder: (_) => const SizedBox.shrink(),
        ),
      );
      await tester.pumpAndSettle();
      expect(steps.screen, 'results');

      navigator.currentState!.pop();
      await tester.pumpAndSettle();

      expect(pages(), ['home', 'results']);
    });

    testWidgets('without a name we know is unknown', (tester) async {
      await open(tester);
      await push(tester, null);
      expect(steps.screen, 'unknown');
      await push(tester, 'ramesh');
      expect(pages(), ['home', 'unknown', 'unknown']);
    });

    testWidgets('the home is the mode\'s, and a change of it is a step', (tester) async {
      await open(tester);
      steps.showHome(AppScreens.home);
      steps.showHome(AppScreens.today);
      expect(steps.screen, 'today');
      await push(tester, AppScreens.hours);
      steps.showHome(AppScreens.home); // signed out under an open page
      expect(steps.screen, 'hours');

      expect(pages(), ['home', 'today', 'hours']);
    });
  });

  group('the interceptor', () {
    Dio dioTo(FakeHttpAdapter api, FaultSteps steps) =>
        fakeDio(api)..interceptors.add(FaultCallInterceptor(steps));

    test('notes an answer, a refusal and no answer, but not a call given up', () async {
      final api = FakeHttpAdapter(
        respond: (request) => switch (request.path) {
          '/v1/localities' => const FakeResponse(500, null, {
            'X-Correlation-Id': [correlationId],
          }),
          '/v1/reports' => throw DioException.connectionError(requestOptions: request, reason: 'x'),
          _ => null,
        },
      );
      final dio = dioTo(api, steps);

      await dio.get<Object?>('/v1/categories', queryParameters: {'q': 'ramesh'});
      await expectLater(dio.get<Object?>('/v1/localities'), throwsA(isA<DioException>()));
      await expectLater(dio.get<Object?>('/v1/reports'), throwsA(isA<DioException>()));
      final cancel = CancelToken()..cancel();
      await expectLater(
        dio.get<Object?>('/v1/search', cancelToken: cancel),
        throwsA(isA<DioException>()),
      );

      expect(
        [for (final step in steps.toJson()) (step['what'], step['status'])],
        [('/v1/categories', 200), ('/v1/localities', 500), ('/v1/reports', 0)],
      );
      expect(steps.recentFailedCall, correlationId);
      expect('${api.requests.first.headers}', isNot(contains('fault')));
    });

    test('a call that began before a sign-out adds nothing after it (M-5)', () async {
      final answer = Completer<Object?>();
      final dio = dioTo(FakeHttpAdapter(respond: (_) => answer.future), steps);
      final waiting = dio.get<Object?>('/v1/me/consents');
      await pumpEventQueue();

      steps.forget();
      answer.complete(
        const FakeResponse(500, null, {
          'X-Correlation-Id': [correlationId],
        }),
      );

      await expectLater(waiting, throwsA(isA<DioException>()));
      expect(steps.toJson(), isEmpty);
      expect(steps.recentFailedCall, isNull);
    });

    test('a call given up on its way is no step', () async {
      final dio = dioTo(FakeHttpAdapter(respond: (_) => Completer<Object?>().future), steps);
      final cancel = CancelToken();
      final waiting = dio.get<Object?>('/v1/categories', cancelToken: cancel);
      final ended = expectLater(waiting, throwsA(isA<DioException>()));
      await pumpEventQueue();

      cancel.cancel();

      await ended;
      expect(steps.toJson(), isEmpty);
    });

    test('a recorder that fails fails no call', () async {
      final printed = collectPrinted();
      final dio = dioTo(FakeHttpAdapter(body: const {'fine': true}), _BrokenSteps());

      expect((await dio.get<Object?>('/v1/categories')).data, {'fine': true});
      expect(printed, [
        'a fault step was not noted: StateError',
        'a fault step was not noted: _TypeError',
      ]);
    });
  });
}

class _BrokenSteps extends FaultSteps {
  _BrokenSteps() : super(DateTime.now);

  @override
  int get session => throw StateError('ramesh');
}
