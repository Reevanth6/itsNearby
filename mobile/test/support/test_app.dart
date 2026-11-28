import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/main.dart';
import 'package:material_ui/material_ui.dart';

/// Answers every request with a fixed status and JSON body, and records the requests it saw.
class FakeHttpAdapter implements HttpClientAdapter {
  FakeHttpAdapter({this.statusCode = 200, this.body = const {'items': <Object>[]}});

  int statusCode;
  Object? body;
  final List<RequestOptions> requests = [];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    return ResponseBody.fromString(
      jsonEncode(body),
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

/// A container wired to the fake API, with Riverpod's automatic retry off so failures are deterministic.
ProviderContainer testContainer(FakeHttpAdapter adapter, {bool hasProviderAccess = false}) {
  final container = ProviderContainer(
    overrides: [dioProvider.overrideWithValue(fakeDio(adapter))],
    retry: (_, _) => null,
  );
  container.read(hasProviderAccessProvider.notifier).update(hasProviderAccess: hasProviderAccess);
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
