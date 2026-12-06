import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/error_reporting.dart';

import '../support/test_app.dart';

void main() {
  test('an error goes to Flutter error reporting with what the app was doing (CS-17)', () {
    final reported = collectReportedErrors();

    reportError(StateError('refused'), StackTrace.current, 'while signing out');

    expect(reported.single.exception, isA<StateError>());
    expect(reported.single.context.toString(), 'while signing out');
  });

  test('a reporter that fails never throws, and prints only its error type (CS-17)', () {
    final previousHandler = FlutterError.onError;
    FlutterError.onError = (_) => throw StateError('reporter down: refresh-1');
    addTearDown(() => FlutterError.onError = previousHandler);
    final printed = <String?>[];
    final previousPrint = debugPrint;
    debugPrint = (message, {wrapWidth}) => printed.add(message);
    addTearDown(() => debugPrint = previousPrint);

    expect(
      () => reportError(StateError('refused'), StackTrace.current, 'while signing out'),
      returnsNormally,
    );
    expect(printed, ['reportError failed while signing out: StateError']);
  });
}
