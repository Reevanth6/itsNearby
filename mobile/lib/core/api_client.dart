import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Base URL. The Android emulator reaches the host machine at 10.0.2.2.
const apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: 'http://10.0.2.2:5080');

final dioProvider = Provider<Dio>((ref) {
  return Dio(BaseOptions(
    baseUrl: apiBaseUrl,
    connectTimeout: const Duration(seconds: 5),
    receiveTimeout: const Duration(seconds: 10),
  ));
});

class Category {
  Category({required this.id, required this.slug, required this.name});
  final String id;
  final String slug;
  final String name;

  factory Category.fromJson(Map<String, dynamic> j) =>
      Category(id: j['id'] as String, slug: j['slug'] as String, name: j['name'] as String);
}

/// GET /v1/categories (API-20.6). Replaced by an OpenAPI-generated client later (ARC-07.5).
final categoriesProvider = FutureProvider.family<List<Category>, String>((ref, lang) async {
  final res = await ref.watch(dioProvider).get<Map<String, dynamic>>('/v1/categories', queryParameters: {'lang': lang});
  final items = (res.data?['items'] as List<dynamic>? ?? []);
  return items.map((e) => Category.fromJson(e as Map<String, dynamic>)).toList();
});
