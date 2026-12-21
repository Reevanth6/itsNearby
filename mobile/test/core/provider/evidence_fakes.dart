import 'dart:async';
import 'dart:typed_data';

import 'package:dio/dio.dart';

// The evidence store as tests see it (ST-054 m3b).

/// The store, as a record of what reached it.
class FakeStore implements HttpClientAdapter {
  FakeStore({this.status = 200});

  int status;
  final requests = <RequestOptions>[];
  final bodies = <List<int>>[];
  bool? closedWithForce;

  /// Holds the answer until completed, so a test can cancel meanwhile.
  Completer<void>? hold;
  DioExceptionType? failure;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    final body = <int>[];
    await for (final chunk in requestStream!) {
      body.addAll(chunk);
    }
    bodies.add(body);
    if (hold case final Completer<void> hold) await Future.any([hold.future, cancelFuture!]);
    if (failure case final DioExceptionType type) {
      throw DioException(requestOptions: options, type: type);
    }
    return ResponseBody.fromString(
      '',
      status,
      headers: {
        'location': ['https://elsewhere.example/'],
      },
    );
  }

  @override
  void close({bool force = false}) => closedWithForce = force;
}
