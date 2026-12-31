import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/faults/app_exits.dart';

import '../../support/faults.dart';
import '../../support/test_app.dart';

// ST-088 design §9.3: the crashes and freezes Android closed the app for, told at the next start.

const _olderBuild = 'ffffffffffffffffffffffffffffffffffffffff';

/// MainActivity's side (ExitRecords.kt).
class FakeExits {
  FakeExits(this.exits, {this.toldUntil = 0}) {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger.setMockMethodCallHandler(
      AppExits.channel,
      (call) async {
        if (failsOn == call.method) throw PlatformException(code: 'SecurityException');
        switch (call.method) {
          case 'mark':
            marked = call.arguments as String;
            return 34;
          case 'read':
            return {'toldUntil': toldUntil, 'exits': exits};
          default:
            toldUntil = call.arguments as int;
            told.add(toldUntil);
            return null;
        }
      },
    );
    addTearDown(
      () => TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(AppExits.channel, null),
    );
  }

  List<Map<String, Object?>> exits;
  int toldUntil;
  String? failsOn;
  String? marked;
  final told = <int>[];
}

Map<String, Object?> exit(int reason, int at, [String? build = release]) => {
  'reason': reason,
  'at': at,
  'release': build,
};

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  late ReporterHarness harness;
  setUp(() => harness = ReporterHarness());

  AppExits exits() => AppExits(now: () => harness.now);
  Future<void> tell({int? version = 34}) =>
      exits().tell(harness.reporter.sender, Future.value(version));

  test('crashes and freezes are told, oldest first, each with its own build', () async {
    // Android answers the newest first; 1 is an exit of its own, 3 low memory, 10 the user's.
    final android = FakeExits([
      exit(6, 900),
      exit(10, 800),
      exit(5, 700, _olderBuild),
      exit(3, 600),
      exit(4, 500, null),
      exit(1, 400),
    ], toldUntil: 300);

    await tell();

    expect(await harness.sent(), [
      for (final (kind, build) in [
        ('crash', 'unknown'),
        ('native-crash', _olderBuild),
        ('freeze', release),
      ])
        {
          'platform': 'android',
          'kind': kind,
          'name': 'other',
          'release': build,
          'androidVersion': 34,
        },
    ]);
    expect(android.told, [500, 700, 900]);
  });

  test('the first time, the crashes of versions that never reported stay untold', () async {
    final android = FakeExits([exit(4, 900), exit(4, 800, null)]);

    await tell();

    expect(android.told, [900]);
  });

  test('two crashes of one build are both told, and none twice', () async {
    final android = FakeExits([exit(4, 900), exit(4, 800), exit(4, 700)], toldUntil: 700);

    await tell();
    await tell();

    expect(await harness.sent(), hasLength(2));
    expect(android.told, [800, 900]);
  });

  test('five a start, and the rest at the next', () async {
    final android = FakeExits([for (var at = 7; at > 0; at--) exit(4, at)]);

    await tell();
    expect(android.told, [1, 2, 3, 4, 5]);
    await tell();
    expect(android.told, [1, 2, 3, 4, 5, 6, 7]);
  });

  for (final status in [202, 400, 413]) {
    test('the API has answered for good with $status', () async {
      harness.api.statusCode = status;
      final android = FakeExits([exit(4, 900)]);

      await tell();

      expect(android.told, [900]);
    });
  }

  for (final status in [404, 429, 500, 503]) {
    test('a $status leaves this one and the newer for the next start', () async {
      harness.api.respond = (_) =>
          FakeResponse(harness.api.requests.length == 1 ? 202 : status, 'x');
      final android = FakeExits([exit(4, 900), exit(4, 800), exit(4, 700)]);

      await tell();

      expect(await harness.sent(), hasLength(2));
      expect(android.told, [700]);
    });
  }

  test('no answer leaves it for the next start too', () async {
    collectPrinted();
    harness.api.respond = (_) => throw StateError('no network');
    final android = FakeExits([exit(4, 900)]);

    await tell();

    expect(android.told, isEmpty);
  });

  test("a build that isn't a commit is unknown, whatever another version left there", () async {
    FakeExits([exit(4, 900, 'Ramesh 98450 12345'), exit(4, 800, '$release\n')]);

    await tell();

    expect((await harness.sent()).map((report) => report['release']), ['unknown', 'unknown']);
  });

  test("a clock that was ahead hides nothing after it is put right (M-7)", () async {
    final now = harness.now.millisecondsSinceEpoch;
    final android = FakeExits([
      exit(4, now + 60000),
      exit(4, now - 1000),
    ], toldUntil: now + 9000000);

    await tell();

    expect(await harness.sent(), hasLength(1));
    expect(android.told, [now - 1000]);
  });

  test('an exit in a shape we don\'t know is passed over', () async {
    final android = FakeExits([
      {'reason': 'Ramesh', 'at': 1, 'release': null},
      exit(4, 900),
    ]);

    await tell();

    expect(android.told, [900]);
  });

  test("the build is left with Android, which says its version", () async {
    final android = FakeExits([]);

    expect(await exits().mark(release), 34);
    expect(android.marked, release);
  });

  test('when nobody answers, nothing is told and nothing throws', () async {
    final printed = collectPrinted();
    expect(await exits().mark(release), isNull);
    await tell(version: null);
    await tell();
    final android = FakeExits([exit(4, 900)])..failsOn = 'told';
    await tell();

    expect(await harness.sent(), hasLength(1));
    expect(android.told, isEmpty);
    expect(printed, [
      'the build was not marked: MissingPluginException',
      'the last exits were not told: MissingPluginException',
      'the last exits were not told: PlatformException',
    ]);
  });
}
