import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// API base URL, set at build time with `--dart-define=API_BASE_URL=...`.
/// The default reaches the developer machine from the Android emulator (10.0.2.2).
const apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: 'http://10.0.2.2:5080');

const _connectTimeout = Duration(seconds: 5);
const _receiveTimeout = Duration(seconds: 10);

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
