import 'dart:async';
import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'fault_description.dart';
import 'fault_steps.dart';
import 'fault_words.dart';

const _maxReports = 20;
const _path = '/v1/events/client-error';
const _platform = 'android';
const _timeout = Duration(seconds: 5);

/// The app's reporter; null when this build doesn't report (design §9.3), which is the default.
final faultReporterProvider = Provider<FaultReporter?>((ref) => null);

/// Sends reports to our own API on a client of its own (ST-088 design §9.3; security M-10): no
/// token, device id or cookie, so a report doesn't say who it was; no redirect; and none of the
/// app's interceptors, so it is no step of its own.
class FaultSender {
  FaultSender(String apiUrl, {HttpClientAdapter? adapter})
    : _client = Dio(
        BaseOptions(
          baseUrl: apiUrl,
          connectTimeout: _timeout,
          sendTimeout: _timeout,
          receiveTimeout: _timeout,
          followRedirects: false,
          validateStatus: (_) => true,
          responseType: ResponseType.bytes,
          contentType: Headers.jsonContentType,
        ),
      ) {
    if (adapter != null) _client.httpClientAdapter = adapter;
  }

  final Dio _client;

  /// The API's status, or null when it gave no answer. It never throws.
  Future<int?> send(Map<String, Object> report) async {
    try {
      final answer = await _client.post<Object?>(_path, data: {'platform': _platform, ...report});
      return answer.statusCode;
    } on Object catch (error) {
      debugPrint('a fault report was not sent: ${error.runtimeType}');
      return null;
    }
  }
}

/// Tells our API that something failed in the app (ST-088 design §9, DEC-118): what and where,
/// never the message, or who it was. It never throws and never reports itself.
class FaultReporter {
  FaultReporter({
    required this.release,
    required this.androidVersion,
    required this.sender,
    required DateTime Function() now,
  }) : steps = FaultSteps(now);

  /// The commit the app was built from.
  final String release;

  /// The phone's API level; null when Android didn't say, and then nothing can be told.
  final Future<int?> androidVersion;
  final FaultSender sender;
  final FaultSteps steps;

  /// Kept by the app's root, so that a fault asks no provider while one is failing.
  bool isSignedIn = false;

  final _sent = <String>{};

  /// Reports [error], once a run for the same fault, and 20 in all.
  void report(FaultKind kind, Object error, StackTrace? stack) {
    try {
      final fault = describeFault(error, stack);
      if (fault == null) return;
      final what = {'kind': kind.word, 'route': steps.screen, ...fault.toJson()};
      if (_sent.length >= _maxReports || !_sent.add(jsonEncode(what))) return;
      unawaited(
        _send({
          ...what,
          'release': release,
          'steps': steps.toJson(),
          'correlationId': ?steps.recentFailedCall,
          'isSignedIn': isSignedIn,
        }),
      );
    } on Object catch (failure) {
      debugPrint('a fault was not reported: ${failure.runtimeType}');
    }
  }

  Future<void> _send(Map<String, Object> report) async {
    // It never fails (AppExits.mark), and neither does the sender.
    final version = await androidVersion;
    if (version != null) await sender.send({...report, 'androidVersion': version});
  }
}
