import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Local-development API, reached from the Android emulator through 10.0.2.2.
const developmentApiBaseUrl = 'http://10.0.2.2:5080';

/// API base URL, set at build time with `--dart-define=API_BASE_URL=...`.
const apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: developmentApiBaseUrl);

const _connectTimeout = Duration(seconds: 5);
const _receiveTimeout = Duration(seconds: 10);

const _maxAutomaticRetries = 2;
const _retryBackoffStep = Duration(seconds: 1);
const _serverErrorStatus = 500;

/// Release builds must call an HTTPS API; otherwise they would silently call a developer machine
/// or send traffic in clear text (architect review ST-005, CS-17, NFR-08 TLS everywhere).
void ensureReleaseConfiguration({required bool isReleaseBuild, String baseUrl = apiBaseUrl}) {
  if (isReleaseBuild && Uri.tryParse(baseUrl)?.scheme != 'https') {
    throw StateError('Release build needs --dart-define=API_BASE_URL=https://... (got "$baseUrl")');
  }
}

/// Riverpod 3 retries failing providers automatically. Retry only failures that can succeed later
/// (network trouble, timeouts, 5xx), at most twice, after 1 s then 2 s, so a dead API shows the
/// error state within seconds. Bad payloads and 4xx answers fail at once.
Duration? appRetryPolicy(int retryCount, Object error) {
  if (retryCount >= _maxAutomaticRetries || !_isTransient(error)) return null;
  return _retryBackoffStep * (retryCount + 1);
}

bool _isTransient(Object error) {
  if (error is! DioException) return false;
  return switch (error.type) {
    DioExceptionType.connectionTimeout ||
    DioExceptionType.sendTimeout ||
    DioExceptionType.receiveTimeout ||
    DioExceptionType.connectionError => true,
    DioExceptionType.badResponse => (error.response?.statusCode ?? 0) >= _serverErrorStatus,
    _ => false,
  };
}

final dioProvider = Provider<Dio>((ref) {
  return Dio(
    BaseOptions(
      baseUrl: apiBaseUrl,
      connectTimeout: _connectTimeout,
      receiveTimeout: _receiveTimeout,
    ),
  );
});

/// Category shortcut on the home screen (API-20.6).
class Category {
  const Category({required this.id, required this.slug, required this.name});

  factory Category.fromJson(Map<String, dynamic> json) => Category(
    id: json['id'] as String,
    slug: json['slug'] as String,
    name: json['name'] as String,
  );

  final String id;
  final String slug;
  final String name;
}

/// GET /v1/categories?lang= (API-20.6). Replaced by an OpenAPI-generated client later (ARC-07.5).
final categoriesProvider = FutureProvider.family<List<Category>, String>((ref, languageCode) async {
  final response = await ref
      .watch(dioProvider)
      .get<Map<String, dynamic>>('/v1/categories', queryParameters: {'lang': languageCode});
  final items = response.data?['items'] as List<dynamic>? ?? const [];
  return [for (final item in items) Category.fromJson(item as Map<String, dynamic>)];
});
