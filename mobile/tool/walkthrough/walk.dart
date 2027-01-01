// Helpers for the Android walkthrough (Docs/testing/workflows/README.md): the app itself, drawn by
// Flutter's test engine at a phone's size, talking to the walkthrough API over real HTTP, with a
// picture of each step. Not a phone: no status bar, no keyboard, no system dialogs, and the phone's
// own pickers are stand-ins.
import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:ui' as ui;

import 'package:dio/dio.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/location/location_store.dart';
import 'package:itsnearby/core/provider/live_status_queue.dart';
import 'package:itsnearby/core/provider/pick_cache.dart';
import 'package:itsnearby/core/search/last_results.dart';
import 'package:itsnearby/core/search/recent_searches.dart';
import 'package:itsnearby/core/session_store.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:itsnearby/main.dart';
import 'package:material_ui/material_ui.dart';

import '../../test/support/last_results.dart';
import '../../test/support/location.dart';
import '../../test/support/recent_searches.dart';
import '../../test/support/test_app.dart';

/// Where the walkthrough API listens, and where the pictures go.
const walkthroughApi = String.fromEnvironment('WALK_API', defaultValue: 'http://localhost:5190');
const picturesFolder = String.fromEnvironment(
  'WALK_OUT',
  defaultValue: '../Docs/testing/workflows/img/android',
);

/// A Pixel 7's screen in logical pixels, drawn at 1.5 pixels each.
const phoneScreen = Size(412, 915);
const pixelRatio = 1.5;

final _boundary = GlobalKey();
final _manifest = <Map<String, Object?>>[];

/// Sends the app's requests to the real API. The request runs in the root zone, outside the test's
/// fake clock, so it moves on whenever [settle] lets real time pass.
class LiveHttpAdapter implements HttpClientAdapter {
  // Made on first use: by then the test has put the real HttpClient back.
  late final _client = HttpClient();
  var inFlight = 0;
  final failures = <String>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) {
    // `cancelFuture` is left alone on purpose: the walkthrough cancels nothing, and a request the
    // app gives up on still ends by itself, so it is counted until then.
    final answer = Completer<ResponseBody>();
    inFlight++;
    Zone.root.run(() async {
      try {
        final body = requestStream == null
            ? null
            : await requestStream.expand((part) => part).toList();
        final request = await _client.openUrl(options.method, options.uri);
        options.headers.forEach((name, value) {
          if (value != null) request.headers.set(name, '$value');
        });
        if (body != null) request.add(body);
        final response = await request.close();
        final bytes = await response.fold<List<int>>([], (all, part) => all..addAll(part));
        final headers = <String, List<String>>{};
        response.headers.forEach((name, values) => headers[name] = values);
        if (response.statusCode >= 500) {
          failures.add('${response.statusCode} ${options.method} ${options.path}');
        }
        answer.complete(ResponseBody.fromBytes(bytes, response.statusCode, headers: headers));
      } on Object catch (error) {
        failures.add('$error ${options.method} ${options.path}');
        answer.completeError(
          DioException.connectionError(requestOptions: options, reason: '$error'),
        );
      } finally {
        inFlight--;
      }
    });
    return answer.future;
  }

  @override
  void close({bool force = false}) => _client.close(force: force);
}

/// One person's phone: the app's stores in memory, the location the phone would report, and the
/// API.
class Phone {
  Phone(this.tester, {double latitude = 12.9299, double longitude = 77.5826}) {
    // flutter_test answers every HttpClient with 400; the walkthrough wants the real one.
    final overridesBefore = HttpOverrides.current;
    HttpOverrides.global = null;
    addTearDown(() => HttpOverrides.global = overridesBefore);
    geolocator = useFakeGeolocator()..fix = () => positionAt(latitude, longitude, accuracy: 12);
    // The phone's keystore, in memory: the report's device id and whatever else isn't overridden
    // below.
    final kept = <String, String>{};
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(_keystore, (call) async {
      final arguments = (call.arguments as Map<Object?, Object?>?) ?? const {};
      final key = arguments['key'] as String?;
      switch (call.method) {
        case 'read':
          return kept[key];
        case 'write':
          kept[key!] = arguments['value']! as String;
        case 'delete':
          kept.remove(key);
        case 'containsKey':
          return kept.containsKey(key);
        case 'readAll':
          return kept;
        case 'deleteAll':
          kept.clear();
      }
      return null;
    });
    addTearDown(
      () => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(_keystore, null),
    );
    // Signing in to call opens the dialler (BUG-047): here a stand-in says that it opened.
    final messenger = tester.binding.defaultBinaryMessenger;
    messenger.setMockMethodCallHandler(_launcher, (_) async => true);
    addTearDown(() => messenger.setMockMethodCallHandler(_launcher, null));
    container = ProviderContainer(
      overrides: [
        dioProvider.overrideWithValue(
          Dio(BaseOptions(baseUrl: walkthroughApi))..httpClientAdapter = http,
        ),
        sessionStoreProvider.overrideWithValue(sessions),
        locationStoreProvider.overrideWithValue(FakeLocationStore()),
        recentSearchStoreProvider.overrideWithValue(FakeRecentSearchStore()),
        lastResultsStoreProvider.overrideWithValue(FakeLastResultsStore()),
        liveStatusQueueStorageProvider.overrideWithValue(FakeLiveStatusQueueStorage()),
        pickCacheProvider.overrideWithValue(FakePickCache()),
      ],
      retry: appRetryPolicy,
    );
    addTearDown(container.dispose);
    // The container doesn't close a Dio it was handed, so its sockets are closed here.
    addTearDown(() => http.close(force: true));
  }

  static const _launcher = MethodChannel('plugins.flutter.io/url_launcher');
  static const _keystore = MethodChannel('plugins.it_nomads.com/flutter_secure_storage');

  final WidgetTester tester;
  final http = LiveHttpAdapter();
  final sessions = FakeSessionStore();
  late final FakeGeolocator geolocator;
  late final ProviderContainer container;

  /// Starts the app on a phone-sized screen.
  Future<void> start() async {
    // The DEBUG ribbon is the test build's, not the app's.
    final ribbonBefore = WidgetsApp.debugAllowBannerOverride;
    WidgetsApp.debugAllowBannerOverride = false;
    addTearDown(() => WidgetsApp.debugAllowBannerOverride = ribbonBefore);
    tester.view.physicalSize = phoneScreen * pixelRatio;
    tester.view.devicePixelRatio = pixelRatio;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(
      RepaintBoundary(
        key: _boundary,
        child: UncontrolledProviderScope(
          container: container,
          child: const ItsNearbyApp(
            locale: Locale('en'),
            supportedLocales: AppLocalizations.supportedLocales,
          ),
        ),
      ),
    );
    await settle();
  }

  /// Lets the API answer and the screen come to rest: real time for the requests, frames for the
  /// app.
  Future<void> settle({int rounds = 60}) async {
    var quiet = 0;
    for (var round = 0; round < rounds && quiet < 3; round++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 40)));
      await tester.pump(const Duration(milliseconds: 120));
      quiet = http.inFlight == 0 && !tester.binding.hasScheduledFrame ? quiet + 1 : 0;
    }
  }

  /// Taps it where it is, and scrolls to it only when it can't be: a picture shows the page as a
  /// person would have it. A tap that would reach nothing stops the run, as the next picture would
  /// be of the wrong screen.
  Future<void> tap(Finder finder) async {
    var target = _tappable(finder.first);
    if (target == null) {
      await tester.ensureVisible(finder.first);
      await tester.pump();
      target = _tappable(finder.first);
    }
    if (target == null) fail('Nothing can be tapped at ${finder.first}');
    // The words inside a button may let the tap through to it, which isn't a miss.
    await tester.tap(target, warnIfMissed: false);
    await settle();
  }

  /// The words themselves, or the button around them: the search box's words let a tap through.
  Finder? _tappable(Finder words) {
    final button = find.ancestor(of: words, matching: find.byType(GestureDetector));
    for (final target in [words, if (button.evaluate().isNotEmpty) button.first]) {
      if (target.hitTestable().evaluate().isNotEmpty) return target;
    }
    return null;
  }

  /// What the phone's own Back does: it also closes a sheet.
  Future<void> back() async {
    await tester.state<NavigatorState>(find.byType(Navigator).first).maybePop();
    await settle();
  }

  Future<void> type(Finder field, String text) async {
    await tester.enterText(field.first, text);
    await settle(rounds: 12);
  }

  /// A picture of the screen as it is now, and a line in the manifest.
  Future<void> shot(String id, String note) async {
    await tester.pump();
    final render = _boundary.currentContext!.findRenderObject()! as RenderRepaintBoundary;
    await tester.runAsync(() async {
      final image = await render.toImage(pixelRatio: pixelRatio);
      final bytes = await image.toByteData(format: ui.ImageByteFormat.png);
      final file = File('$picturesFolder/$id.png');
      file.parent.createSync(recursive: true);
      file.writeAsBytesSync(bytes!.buffer.asUint8List());
      image.dispose();
    });
    _manifest.add({'id': id, 'note': note});
    // ignore: avoid_print
    print('  shot $id');
  }

  /// Every text on the screen, for whoever writes the next step.
  void outline() {
    final texts = find
        .byType(Text)
        .evaluate()
        .map((element) => (element.widget as Text).data)
        .whereType<String>();
    // ignore: avoid_print
    print('--- ${texts.join(' | ')}');
  }

  /// The newest sign-in code sent to the phone number, from the Development-only inbox.
  Future<String> codeFor(String mobile) async {
    late String code;
    await tester.runAsync(() async {
      final client = HttpClient();
      try {
        final request = await client.getUrl(Uri.parse('$walkthroughApi/dev/otp-inbox'));
        final text = await utf8.decodeStream(await request.close());
        code = (jsonDecode(text) as Map<String, Object?>)['+91$mobile']! as String;
      } finally {
        client.close();
      }
    });
    return code;
  }
}

/// Loads the fonts the app bundles, and no other: the pictures have real letters instead of the
/// test font's boxes, and an icon whose font the app doesn't bring is the box a phone would show
/// (BUG-048).
Future<void> loadFonts() async {
  final manifest = jsonDecode(await rootBundle.loadString('FontManifest.json')) as List<Object?>;
  for (final entry in manifest.cast<Map<String, Object?>>()) {
    final family = entry['family']! as String;
    final loader = FontLoader(family);
    for (final font in (entry['fonts']! as List<Object?>).cast<Map<String, Object?>>()) {
      loader.addFont(rootBundle.load(font['asset']! as String));
    }
    await loader.load();
  }
}

/// Writes the manifest of this run next to the pictures.
void writeManifest(String name) {
  File('$picturesFolder/$name.json')
    ..parent.createSync(recursive: true)
    ..writeAsStringSync(const JsonEncoder.withIndent(' ').convert(_manifest));
}
