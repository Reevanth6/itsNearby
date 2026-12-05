import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/main.dart';
import 'package:material_ui/material_ui.dart';

/// Answers every request with a fixed status and JSON body, or the body [respond] picks for the
/// request, and records the requests it saw.
class FakeHttpAdapter implements HttpClientAdapter {
  FakeHttpAdapter({this.statusCode = 200, this.body = const {'items': <Object>[]}, this.respond});

  int statusCode;
  Object? body;
  Object? Function(RequestOptions request)? respond;
  final List<RequestOptions> requests = [];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    return ResponseBody.fromString(
      jsonEncode(respond?.call(options) ?? body),
      statusCode,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

Dio fakeDio(FakeHttpAdapter adapter) =>
    Dio(BaseOptions(baseUrl: 'http://api.test'))..httpClientAdapter = adapter;

/// A container wired to the fake API. It uses the same retry policy the app ships with, so error
/// paths are tested the way users experience them (architect review ST-005).
ProviderContainer testContainer(FakeHttpAdapter adapter, {bool hasProviderAccess = false}) {
  final container = ProviderContainer(
    overrides: [dioProvider.overrideWithValue(fakeDio(adapter))],
    retry: appRetryPolicy,
  );
  container.read(hasProviderAccessProvider.notifier).setHasProviderAccess(hasProviderAccess);
  return container;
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
      child: ItsNearbyApp(locale: locale),
    ),
  );
  await tester.pumpAndSettle();
}
