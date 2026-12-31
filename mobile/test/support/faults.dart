import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/faults/fault_reporter.dart';

import 'test_app.dart';

const release = '0123456789abcdef0123456789abcdef01234567';
const correlationId = '6f1c1b1e-0f5a-4c57-9d55-0d3c5a0f9e21';

/// A reporter whose reports go to [api], a fake of our own API, at a time the test moves.
class ReporterHarness {
  ReporterHarness({Future<int?>? androidVersion, HttpClientAdapter? adapter}) {
    reporter = FaultReporter(
      release: release,
      androidVersion: androidVersion ?? Future.value(34),
      sender: FaultSender('https://api.test', adapter: adapter ?? api),
      now: () => now,
    );
  }

  final api = FakeHttpAdapter(statusCode: 202);
  DateTime now = DateTime.utc(2027, 1, 15, 6, 30);
  late final FaultReporter reporter;

  /// The reports sent, once those under way have gone.
  Future<List<Map<String, dynamic>>> sent() async {
    await pumpEventQueue();
    return [
      for (final request in api.requests)
        jsonDecode(jsonEncode(request.data)) as Map<String, dynamic>,
    ];
  }
}

/// Collects what is printed until the test ends.
List<String?> collectPrinted() {
  final printed = <String?>[];
  final previous = debugPrint;
  debugPrint = (message, {wrapWidth}) => printed.add(message);
  addTearDown(() => debugPrint = previous);
  return printed;
}
