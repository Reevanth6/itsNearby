import 'package:flutter/foundation.dart' show ErrorDescription, FlutterError, FlutterErrorDetails;

/// Reports an error the app handled but the team should see: an API answer it couldn't read, a
/// Keystore that refused. It goes to Flutter's error reporting, where crash reporting will hook in
/// (CS-17). [context] says what the app was doing; never put tokens, codes or phones in it.
void reportError(Object error, StackTrace stack, String context) => FlutterError.reportError(
  FlutterErrorDetails(
    exception: error,
    stack: stack,
    library: 'itsnearby',
    context: ErrorDescription(context),
  ),
);
