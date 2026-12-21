import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';

void main() {
  DioException answered(
    int? status,
    Object? body, {
    Map<String, List<String>> headers = const {},
  }) => DioException(
    requestOptions: RequestOptions(path: '/v1/auth/otp/challenges'),
    type: DioExceptionType.badResponse,
    response: Response<Object?>(
      requestOptions: RequestOptions(),
      statusCode: status,
      data: body,
      headers: Headers.fromMap(headers),
    ),
  );

  test('a problem+json answer gives its status, code and Retry-After (03 §4.2)', () {
    final problem = ApiProblem.fromDio(
      answered(
        429,
        {'code': 'rate_limited', 'title': 'Too many attempts.'},
        headers: {
          'retry-after': ['42'],
        },
      ),
    );

    expect((problem.status, problem.code, problem.retryAfterSeconds), (429, 'rate_limited', 42));
    expect(problem.toString(), 'ApiProblem(429, rate_limited)');
  });

  test('an answer that is not problem+json, like a proxy page, is unknown', () {
    final problem = ApiProblem.fromDio(answered(502, '<html>Bad gateway</html>'));

    expect((problem.status, problem.code, problem.retryAfterSeconds), (502, 'unknown', null));
  });

  test('a code that is not text is unknown, and a missing status is 0', () {
    final problem = ApiProblem.fromDio(answered(null, {'code': 42}));

    expect((problem.status, problem.code), (0, 'unknown'));
  });

  test('a Retry-After that is not a number of seconds is ignored', () {
    final problem = ApiProblem.fromDio(
      answered(
        429,
        {'code': 'rate_limited'},
        headers: {
          'retry-after': ['Wed, 21 Oct 2026 07:28:00 GMT'],
        },
      ),
    );

    expect(problem.retryAfterSeconds, isNull);
  });

  for (final type in [
    DioExceptionType.connectionTimeout,
    DioExceptionType.sendTimeout,
    DioExceptionType.receiveTimeout,
    DioExceptionType.connectionError,
  ]) {
    test('$type means the API could not be reached', () {
      final problem = ApiProblem.fromDio(
        DioException(requestOptions: RequestOptions(), type: type),
      );

      expect(problem, same(ApiProblem.network));
    });
  }

  test('a cancelled request or another failure without an answer is unknown', () {
    for (final type in [DioExceptionType.cancel, DioExceptionType.unknown]) {
      expect(
        ApiProblem.fromDio(DioException(requestOptions: RequestOptions(), type: type)),
        same(ApiProblem.unknown),
      );
    }
  });

  test("a validation problem's errors[] give each field and code, the API's messages left out", () {
    final problem = ApiProblem.fromDio(
      answered(400, {
        'code': 'validation_failed',
        'errors': [
          {'field': 'regular[2]', 'code': 'overlap', 'message': 'Overlaps regular[0].'},
          {'field': 'regular[3]'},
          'not an object',
          {'field': 'regular[4]', 'code': 'empty_interval'},
        ],
      }),
    );

    expect(
      [for (final error in problem.errors) (error.field, error.code)],
      [('regular[2]', 'overlap'), ('regular[4]', 'empty_interval')],
      reason: 'an item without a field and a code is skipped',
    );
  });

  test('a problem without errors[], or with them of another shape, has none', () {
    expect(ApiProblem.fromDio(answered(400, {'code': 'validation_failed'})).errors, isEmpty);
    expect(ApiProblem.fromDio(answered(400, {'errors': 'regular'})).errors, isEmpty);
    expect(ApiProblem.network.errors, isEmpty);
  });
}
