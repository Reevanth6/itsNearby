import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/core/clock.dart';
import 'package:itsnearby/core/location/location_store.dart';
import 'package:itsnearby/core/provider/live_status_queue.dart';
import 'package:itsnearby/core/provider/pick_cache.dart';
import 'package:itsnearby/core/search/last_results.dart';
import 'package:itsnearby/core/search/recent_searches.dart';
import 'package:itsnearby/core/session_store.dart';
import 'package:itsnearby/features/customer/results/results_controller.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:itsnearby/main.dart';
import 'package:material_ui/material_ui.dart';

import 'last_results.dart';
import 'location.dart';
import 'recent_searches.dart';

/// One answer with its own status and headers. A null body is an empty one (a 204); an error
/// status comes as problem+json, like the API's (03 §4.2).
class FakeResponse {
  const FakeResponse(this.statusCode, [this.body, this.headers = const {}]) : page = null;

  /// A web page instead of JSON, as a proxy or CDN in the way answers.
  const FakeResponse.page(this.statusCode, String this.page) : body = null, headers = const {};

  final int statusCode;
  final Object? body;
  final Map<String, List<String>> headers;
  final String? page;
}

/// Answers every request with a fixed status and JSON body, or with what [respond] picks for the
/// request (a body, a [FakeResponse], or a future of either to hold the answer back), and records
/// the requests it saw. Three lookups are the exception, though [statusCode] still applies: the
/// location chip's approximate area always gets [approximateAreaAnswer], a search (API-20.1) what
/// [searchAnswer] picks, and the home's "Nearby" what [nearbyAnswer] picks; none gets [respond] or
/// [body].
class FakeHttpAdapter implements HttpClientAdapter {
  FakeHttpAdapter({this.statusCode = 200, this.body = const {'items': <Object>[]}, this.respond});

  int statusCode;
  Object? body;
  FutureOr<Object?> Function(RequestOptions request)? respond;
  final List<RequestOptions> requests = [];

  /// The answer to the location chip's approximate-area lookup (LOC-01.7), which every home makes
  /// while nothing is chosen: an IP whose area isn't known, unless a test says otherwise.
  FutureOr<Object?> approximateAreaAnswer = const {'locality': null, 'attribution': null};

  /// The answer to a search (ST-036): no results within 5 km, unless a test says otherwise.
  FutureOr<Object?> Function(RequestOptions request) searchAnswer = (_) => emptySearchAnswer;

  /// The answer to the home's "Nearby" (API-20.5), which every home with a place asks for: no
  /// business there, unless a test says otherwise.
  FutureOr<Object?> Function(RequestOptions request) nearbyAnswer = (_) => const {
    'nearby': <Object>[],
  };

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    final answer = switch (options.path) {
      '/v1/geocode/approximate-area' => await approximateAreaAnswer,
      '/v1/search' => await searchAnswer(options),
      '/v1/discovery/home' => await nearbyAnswer(options),
      _ => await respond?.call(options) ?? body,
    };
    if (answer is FakeResponse) return _responseOf(answer);
    return ResponseBody.fromString(
      jsonEncode(answer),
      statusCode,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  static ResponseBody _responseOf(FakeResponse answer) {
    final page = answer.page;
    if (page != null) {
      return ResponseBody.fromString(
        page,
        answer.statusCode,
        headers: {
          Headers.contentTypeHeader: ['text/html; charset=utf-8'],
        },
      );
    }
    final body = answer.body;
    final contentType = answer.statusCode >= 400
        ? 'application/problem+json'
        : Headers.jsonContentType;
    return ResponseBody.fromString(
      body == null ? '' : jsonEncode(body),
      answer.statusCode,
      headers: {
        if (body != null) Headers.contentTypeHeader: [contentType],
        ...answer.headers,
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

/// API-20.1's answer with no results, from 5 km.
const emptySearchAnswer = {
  'query': {'raw': '', 'normalized': ''},
  'location': {'radiusKm': 5},
  'results': <Object>[],
  'nextCursor': null,
  'notices': <Object>[],
};

/// An API problem answer (03 §4.2).
FakeResponse problem(int status, String code, {int? retryAfterSeconds}) => FakeResponse(
  status,
  {'code': code, 'title': code, 'status': status},
  {
    if (retryAfterSeconds != null) 'retry-after': ['$retryAfterSeconds'],
  },
);

/// The secure store in memory. [failure], when set, is thrown by every call but [deviceId].
class FakeSessionStore implements SessionStore {
  FakeSessionStore({this.refreshToken});

  String? refreshToken;
  Exception? failure;

  @override
  Future<String?> readRefreshToken() async {
    _failIfAsked();
    return refreshToken;
  }

  @override
  Future<void> writeRefreshToken(String refreshToken) async {
    _failIfAsked();
    this.refreshToken = refreshToken;
  }

  @override
  Future<void> deleteRefreshToken() async {
    _failIfAsked();
    refreshToken = null;
  }

  @override
  Future<String> deviceId() async => 'device-1';

  void _failIfAsked() {
    final failure = this.failure;
    if (failure != null) throw failure;
  }
}

/// The live-status queue's store in memory. [failure], when set, is thrown by every call.
class FakeLiveStatusQueueStorage implements LiveStatusQueueStorage {
  FakeLiveStatusQueueStorage([this.kept]);

  String? kept;
  Exception? failure;

  @override
  Future<String?> read() async {
    _failIfAsked();
    return kept;
  }

  @override
  Future<void> write(String queue) async {
    _failIfAsked();
    kept = queue;
  }

  @override
  Future<void> delete() async {
    _failIfAsked();
    kept = null;
  }

  void _failIfAsked() {
    final failure = this.failure;
    if (failure != null) throw failure;
  }
}

/// The pickers' cache, as a record of what was asked of it.
class FakePickCache implements PickCache {
  final forgotten = <String>[];
  var sweeps = 0;

  /// The picks' bytes, by path.
  final files = <String, Uint8List>{};

  /// Holds each read until it completes, so a test sees the run preparing.
  Completer<void>? readHold;

  @override
  Future<Uint8List?> read(String path, {required int maxBytes}) async {
    await readHold?.future;
    final bytes = files[path]!;
    return bytes.length > maxBytes ? null : bytes;
  }

  @override
  Future<void> forget(String path) async => forgotten.add(path);

  @override
  Future<void> sweep() async => sweeps++;
}

/// Collects what the app reports through `reportError` until the test ends, in a plain `test` (a
/// `testWidgets` test takes them with `tester.takeException()`).
List<FlutterErrorDetails> collectReportedErrors() {
  final reported = <FlutterErrorDetails>[];
  final previousHandler = FlutterError.onError;
  FlutterError.onError = reported.add;
  addTearDown(() => FlutterError.onError = previousHandler);
  return reported;
}

Dio fakeDio(FakeHttpAdapter adapter) =>
    Dio(BaseOptions(baseUrl: 'http://api.test'))..httpClientAdapter = adapter;

/// A container wired to the fake API and in-memory session, location and recent-search stores. It
/// uses the same retry policy the app ships with, so error paths are tested the way users
/// experience them (architect review ST-005). [hasProviderAccess] stands in for a signed-in
/// provider. [overrides] come after these, for a test's own value of another provider.
ProviderContainer testContainer(
  FakeHttpAdapter adapter, {
  bool hasProviderAccess = false,
  SessionStore? store,
  LocationStore? locationStore,
  RecentSearchStore? recentSearchStore,
  LastResultsStore? lastResultsStore,
  LiveStatusQueueStorage? liveStatusQueueStorage,
  PickCache? pickCache,
  DateTime Function()? clock,
  List<Override> overrides = const [],
}) => ProviderContainer(
  overrides: [
    dioProvider.overrideWithValue(fakeDio(adapter)),
    sessionStoreProvider.overrideWithValue(store ?? FakeSessionStore()),
    locationStoreProvider.overrideWithValue(locationStore ?? FakeLocationStore()),
    recentSearchStoreProvider.overrideWithValue(recentSearchStore ?? FakeRecentSearchStore()),
    lastResultsStoreProvider.overrideWithValue(lastResultsStore ?? FakeLastResultsStore()),
    liveStatusQueueStorageProvider.overrideWithValue(
      liveStatusQueueStorage ?? FakeLiveStatusQueueStorage(),
    ),
    // The phone's cache isn't there in a test: picked files and sweeps are counted instead.
    pickCacheProvider.overrideWithValue(pickCache ?? FakePickCache()),
    if (clock != null) clockProvider.overrideWithValue(clock),
    if (hasProviderAccess) isProviderModeAvailableProvider.overrideWithValue(true),
    // A 503's wait without its random part, so tests know when Try again comes back.
    busyJitterProvider.overrideWithValue(() => Duration.zero),
    ...overrides,
  ],
  retry: appRetryPolicy,
);

/// A search opened the results for [text] (ST-036); goes back to the screen it came from.
Future<void> leaveResultsFor(WidgetTester tester, String text) async {
  expect(find.bySemanticsLabel(RegExp('^Results for “${RegExp.escape(text)}”')), findsOneWidget);
  await tester.pageBack();
  await tester.pumpAndSettle();
}

/// Android ending the app in the background and starting it again from its saved state
/// (SRCH-06.1). Unlike `tester.restartAndRestore`, the providers no one listens to are dropped
/// first, as a new process has none; the container's kept stores stand for the phone's.
Future<void> restartFromSavedState(
  WidgetTester tester,
  ProviderContainer container, {
  Locale locale = const Locale('en'),
}) async {
  final saved = tester.binding.restorationManager.restorationData;
  // The scope stays: Riverpod disposes providers on its frames.
  await tester.pumpWidget(
    UncontrolledProviderScope(container: container, child: const SizedBox.shrink()),
  );
  await tester.pump();
  tester.binding.restorationManager.restoreFrom(saved);
  await pumpApp(tester, container, locale: locale);
}

/// Pumps the real app with the given container and language and waits for the first frame to settle.
Future<void> pumpApp(
  WidgetTester tester,
  ProviderContainer container, {
  Locale locale = const Locale('en'),
}) async {
  await tester.pumpWidget(
    UncontrolledProviderScope(
      container: container,
      child: ItsNearbyApp(locale: locale, supportedLocales: AppLocalizations.supportedLocales),
    ),
  );
  await tester.pumpAndSettle();
}
