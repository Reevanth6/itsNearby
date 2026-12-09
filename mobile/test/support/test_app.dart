import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/core/clock.dart';
import 'package:itsnearby/core/location/location_store.dart';
import 'package:itsnearby/core/search/recent_searches.dart';
import 'package:itsnearby/core/session_store.dart';
import 'package:itsnearby/main.dart';
import 'package:material_ui/material_ui.dart';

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
/// the requests it saw. The location chip's approximate-area lookup is the exception: it always
/// gets [approximateAreaAnswer], never [respond] or [body], though [statusCode] still applies.
class FakeHttpAdapter implements HttpClientAdapter {
  FakeHttpAdapter({this.statusCode = 200, this.body = const {'items': <Object>[]}, this.respond});

  int statusCode;
  Object? body;
  FutureOr<Object?> Function(RequestOptions request)? respond;
  final List<RequestOptions> requests = [];

  /// The answer to the location chip's approximate-area lookup (LOC-01.7), which every home makes
  /// while nothing is chosen: an IP whose area isn't known, unless a test says otherwise.
  FutureOr<Object?> approximateAreaAnswer = const {'locality': null, 'attribution': null};

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    final answer = options.path == '/v1/geocode/approximate-area'
        ? await approximateAreaAnswer
        : await respond?.call(options) ?? body;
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
/// provider.
ProviderContainer testContainer(
  FakeHttpAdapter adapter, {
  bool hasProviderAccess = false,
  SessionStore? store,
  LocationStore? locationStore,
  RecentSearchStore? recentSearchStore,
  DateTime Function()? clock,
}) => ProviderContainer(
  overrides: [
    dioProvider.overrideWithValue(fakeDio(adapter)),
    sessionStoreProvider.overrideWithValue(store ?? FakeSessionStore()),
    locationStoreProvider.overrideWithValue(locationStore ?? FakeLocationStore()),
    recentSearchStoreProvider.overrideWithValue(recentSearchStore ?? FakeRecentSearchStore()),
    if (clock != null) clockProvider.overrideWithValue(clock),
    if (hasProviderAccess) hasProviderAccessProvider.overrideWithValue(true),
  ],
  retry: appRetryPolicy,
);

/// Pumps the real app with the given container and language and waits for the first frame to settle.
Future<void> pumpApp(
  WidgetTester tester,
  ProviderContainer container, {
  Locale locale = const Locale('en'),
}) async {
  await tester.pumpWidget(
    UncontrolledProviderScope(
      container: container,
      child: ItsNearbyApp(locale: locale),
    ),
  );
  await tester.pumpAndSettle();
}
