import 'package:dio/dio.dart';

/// An API problem (03 §4.2): the HTTP status and the problem `code`. Status 0 with code `network`
/// means the API could not be reached or did not answer in time.
class ApiProblem implements Exception {
  const ApiProblem(this.status, this.code, {this.retryAfterSeconds, this.errors = const []});

  /// The problem a failed request stands for.
  factory ApiProblem.fromDio(DioException error) {
    final response = error.response;
    if (response != null) {
      return ApiProblem(
        response.statusCode ?? 0,
        _codeOf(response.data),
        retryAfterSeconds: int.tryParse(response.headers.value('retry-after') ?? ''),
        errors: _errorsOf(response.data),
      );
    }
    return switch (error.type) {
      DioExceptionType.connectionTimeout ||
      DioExceptionType.sendTimeout ||
      DioExceptionType.receiveTimeout ||
      DioExceptionType.connectionError => network,
      _ => unknown,
    };
  }

  static const network = ApiProblem(0, 'network');
  static const unknown = ApiProblem(0, 'unknown');

  final int status;
  final String code;

  /// The wait a 429 asks for, from its Retry-After header.
  final int? retryAfterSeconds;

  /// A `validation_failed` problem's `errors[]` (03 §4.2): which fields were refused, and why.
  /// Empty for any other problem.
  final List<FieldProblem> errors;

  /// A problem+json body's code; `unknown` for anything else (a proxy's error page).
  static String _codeOf(Object? body) => switch (body) {
    {'code': final String code} => code,
    _ => 'unknown',
  };

  /// The `errors[]` items that name a field and a code; any other item is skipped, and so are
  /// their messages, which are the API's English (the screen words its own).
  static List<FieldProblem> _errorsOf(Object? body) => switch (body) {
    {'errors': final List<dynamic> errors} => [
      for (final error in errors)
        if (error case {'field': final String field, 'code': final String code})
          FieldProblem(field, code),
    ],
    _ => const [],
  };

  @override
  String toString() => 'ApiProblem($status, $code)';
}

/// One item of a problem's `errors[]`: the field as the API names it ("regular[2]") and its code.
class FieldProblem {
  const FieldProblem(this.field, this.code);

  final String field;
  final String code;
}
