import 'package:flutter/foundation.dart'
    show ErrorDescription, FlutterError, FlutterErrorDetails, debugPrint;

/// Reports an error the app handled but the team should see: an API answer it couldn't read, a
/// Keystore that refused. It goes to Flutter's error reporting, where crash reporting (ST-088) will
/// hook in (CS-17). [context] says what the app was doing; never put tokens, codes or phones in it.
///
/// It never throws: callers report from inside their own error handling (and the session lock), so
/// a reporter that fails must not undo that. Its failure is printed by type only, as its message
/// could carry data.
void reportError(Object error, StackTrace stack, String context) {
  try {
    FlutterError.reportError(
      FlutterErrorDetails(
        exception: error,
        stack: stack,
        library: 'itsnearby',
        context: ErrorDescription(context),
      ),
    );
  } on Object catch (reporterFailure) {
    debugPrint('reportError failed $context: ${reporterFailure.runtimeType}');
  }
}
