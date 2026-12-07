import 'package:dio/dio.dart';

/// An API problem (03 §4.2): the HTTP status and the problem `code`. Status 0 with code `network`
/// means the API could not be reached or did not answer in time.
class ApiProblem implements Exception {
  const ApiProblem(this.status, this.code, {this.retryAfterSeconds});

  /// The problem a failed request stands for.
  factory ApiProblem.fromDio(DioException error) {
    final response = error.response;
    if (response != null) {
      return ApiProblem(
        response.statusCode ?? 0,
        _codeOf(response.data),
        retryAfterSeconds: int.tryParse(response.headers.value('retry-after') ?? ''),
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

  /// A problem+json body's code; `unknown` for anything else (a proxy's error page).
  static String _codeOf(Object? body) => switch (body) {
    {'code': final String code} => code,
    _ => 'unknown',
  };

  @override
  String toString() => 'ApiProblem($status, $code)';
}
