import 'package:dio/dio.dart';

import 'api_problem.dart';
import 'error_reporting.dart';

/// [answer]'s JSON object as [read] reads it. Any other body (a web page from a proxy or CDN, an
/// empty one, a field missing, renamed or of another type) is an [ApiProblem] too, so the callers
/// that handle [Exception]s handle it: a [TypeError] would pass them by (CS-17).
///
/// A field the app can't read is also reported, so a changed API shows up. A body that is not a
/// JSON object at all is not: it is nearly always something in the way (a proxy's page, an empty
/// body), and there is no field to name.
T readAnswer<T>(Response<Object?> answer, T Function(Map<String, dynamic> json) read) {
  final body = answer.data;
  if (body is! Map<String, dynamic>) throw _unexpected(answer);
  try {
    return read(body);
  } on TypeError catch (error, stack) {
    _reportUnreadable(answer, error, stack);
    throw _unexpected(answer);
  } on FormatException catch (error, stack) {
    // Without its source: the text that didn't parse came from the body, which can hold tokens.
    _reportUnreadable(answer, FormatException(error.message), stack);
    throw _unexpected(answer);
  }
}

void _reportUnreadable(Response<Object?> answer, Object error, StackTrace stack) =>
    reportError(error, stack, 'while reading ${answer.requestOptions.path}');

// A response Dio hands back always has its status, so the `!` can't fail (a `??` here would be a
// branch no test can reach).
ApiProblem _unexpected(Response<Object?> answer) =>
    ApiProblem(answer.statusCode!, ApiProblem.unknown.code);
