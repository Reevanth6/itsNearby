import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/core/error_reporting.dart';
import 'package:itsnearby/core/faults/app_exits.dart';
import 'package:itsnearby/core/faults/fault_reporter.dart';
import 'package:itsnearby/core/faults/fault_reporting.dart';
import 'package:itsnearby/main.dart' as app;
import 'package:material_ui/material_ui.dart';

import '../../features/provider/today_test_support.dart';
import '../../support/faults.dart';
import '../../support/test_app.dart';

// ST-088 design §9.3: which build reports, and what it hears.

void main() {
  final binding = TestWidgetsFlutterBinding.ensureInitialized();
  late ReporterHarness harness;
  late List<String> asked;

  setUp(() {
    harness = ReporterHarness();
    asked = [];
    final flutterHandler = FlutterError.onError;
    final handler = PlatformDispatcher.instance.onError;
    binding.defaultBinaryMessenger.setMockMethodCallHandler(AppExits.channel, (call) async {
      asked.add(call.method);
      return call.method == 'mark'
          ? 34
          : {
              'toldUntil': 0,
              'exits': [
                {'reason': 4, 'at': 900, 'release': release},
              ],
            };
    });
    addTearDown(() {
      FlutterError.onError = flutterHandler;
      PlatformDispatcher.instance.onError = handler;
      binding.defaultBinaryMessenger.setMockMethodCallHandler(AppExits.channel, null);
    });
  });

  FaultReporter? start({
    bool isReleaseBuild = true,
    String asked = 'on',
    String build = release,
    String apiUrl = 'https://api.test',
  }) => startFaultReporting(
    isReleaseBuild: isReleaseBuild,
    asked: asked,
    release: build,
    apiUrl: apiUrl,
    sender: harness.reporter.sender,
    now: () => harness.now,
  );

  test('a build reports only when it is asked to, and says which build it is', () {
    final handler = FlutterError.onError;

    expect(startFaultReporting(isReleaseBuild: false), isNull); // as every build is by default
    expect(start(asked: 'yes'), isNull);
    expect(start(build: 'local'), isNull);
    expect(start(apiUrl: 'http://api.test'), isNull); // M-10
    expect(FlutterError.onError, same(handler));
    expect(asked, isEmpty);

    expect(start(), isNotNull);
    expect(start(isReleaseBuild: false, apiUrl: 'http://10.0.2.2:5080'), isNotNull);
  });

  test('only on Android', () {
    debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
    addTearDown(() => debugDefaultTargetPlatformOverride = null);

    expect(start(), isNull);
  });

  test('it sends to the API of the build when it is given no other', () {
    expect(
      startFaultReporting(isReleaseBuild: false, asked: 'on', release: release)!.sender,
      isA<FaultSender>(),
    );
  });

  testWidgets('the last crash is told after the first frame', (tester) async {
    Future<void> settle() async {
      for (var turn = 0; turn < 5; turn++) {
        // The call's timers are in the test's time, and its bytes in real time.
        await tester.pump(const Duration(milliseconds: 1));
        await tester.runAsync(pumpEventQueue);
      }
    }

    // The starts of the tests before this one still wait for a frame.
    await tester.pumpWidget(const SizedBox.shrink());
    await settle();
    asked.clear();
    harness.api.requests.clear();

    start();
    await tester.runAsync(pumpEventQueue);
    expect(asked, ['mark']);
    await tester.pumpWidget(const Placeholder());
    await settle();

    expect(asked, ['mark', 'read', 'told']);
    expect(harness.api.requests.single.data, containsPair('kind', 'crash'));
  });

  test(
    "what Flutter caught, what we did and what nobody did, each heard before by others",
    () async {
      final heard = <Object>[];
      FlutterError.onError = (details) => heard.add(details.exception);
      PlatformDispatcher.instance.onError = (error, _) {
        heard.add(error);
        return true;
      };
      start();
      final framework = StateError('framework');
      final ours = ArgumentError('ours');
      // Of a type of its own, or it would be left out as the same fault again.
      final silent = UnsupportedError('silent');
      const nobodys = FormatException('nobody');

      FlutterError.reportError(FlutterErrorDetails(exception: framework));
      reportError(ours, StackTrace.current, 'while reading /v1/branches/ramesh');
      FlutterError.reportError(FlutterErrorDetails(exception: silent, silent: true));
      final isHandled = PlatformDispatcher.instance.onError!(nobodys, StackTrace.current);

      expect(isHandled, isTrue);
      expect(heard, [framework, ours, silent, nobodys]);
      final sent = await harness.sent();
      expect(
        [for (final report in sent) (report['kind'], report['name'])],
        [
          ('framework', 'StateError'),
          ('handled', 'ArgumentError'),
          ('uncaught', 'FormatException'),
        ],
      );
      expect('$sent', isNot(contains('ramesh')));
    },
  );

  test("with nobody before it, the system still hears what nobody handled", () {
    FlutterError.onError = null;
    PlatformDispatcher.instance.onError = null;
    start();

    FlutterError.reportError(FlutterErrorDetails(exception: StateError('x')));
    expect(PlatformDispatcher.instance.onError!(StateError('x'), StackTrace.current), isFalse);
  });

  group('the app', () {
    ProviderScope rootOf(FaultReporter? reporter) => app.itsNearbyRoot(
      isReleaseBuild: false,
      startReporting: ({required isReleaseBuild}) => reporter,
    ) as ProviderScope;

    test('reporting starts before the build is checked, so a wrong one is heard', () {
      var hasStarted = false;

      expect(
        () => app.itsNearbyRoot(
          isReleaseBuild: true,
          startReporting: ({required isReleaseBuild}) {
            hasStarted = isReleaseBuild;
            return null;
          },
        ),
        throwsStateError,
      );
      expect(hasStarted, isTrue);
    });

    test('its scope has the reporter, and its ear on every provider', () {
      final container = ProviderContainer(overrides: rootOf(harness.reporter).overrides);
      addTearDown(container.dispose);

      expect(container.read(faultReporterProvider), same(harness.reporter));
      expect(rootOf(harness.reporter).observers!.single, isA<FaultProviderObserver>());
      expect(rootOf(null).observers, isEmpty);
    });

    test('an answer that changed its shape is heard, though no screen says so (A-1)', () async {
      final api = FakeHttpAdapter(
        body: {
          'items': [
            {'id': 7, 'slug': 'ramesh'},
          ],
        },
      );
      final container = ProviderContainer(
        overrides: [dioProvider.overrideWithValue(fakeDio(api))],
        observers: [FaultProviderObserver(harness.reporter)],
        retry: (_, _) => null,
      );
      addTearDown(container.dispose);
      const query = (languageCode: 'en', cluster: null, parentId: null, q: null);
      container.listen(categoriesProvider(query), (_, _) {}, onError: (_, _) {});
      await pumpEventQueue();

      final report = (await harness.sent()).single;
      expect(report, containsPair('name', 'TypeError'));
      expect(report, containsPair('problem', 'wrong-type'));
      expect((report['frames'] as List).first, containsPair('file', 'core/api_client.dart'));
    });

    test("the app's calls are steps when it reports, and only then", () {
      for (final (reporter, count) in [(harness.reporter, 1), (null, 0)]) {
        final container = ProviderContainer(
          overrides: [faultReporterProvider.overrideWithValue(reporter)],
        );
        addTearDown(container.dispose);
        final before = ProviderContainer();
        addTearDown(before.dispose);
        expect(
          container.read(dioProvider).interceptors.length -
              before.read(dioProvider).interceptors.length,
          count,
        );
      }
    });

    testWidgets('tells the reporter who is there and which home it is', (tester) async {
      final container = (await openToday(
        tester,
        overrides: [faultReporterProvider.overrideWithValue(harness.reporter)],
      )).container;
      expect((harness.reporter.isSignedIn, harness.reporter.steps.screen), (true, 'today'));

      container.read(appModeProvider.notifier).switchToCustomer();
      await tester.pumpAndSettle();
      expect(harness.reporter.steps.screen, 'home');
      expect(
        [for (final step in harness.reporter.steps.toJson()) step['what']],
        ['home', 'today', 'home'],
      );
    });
  });
}
