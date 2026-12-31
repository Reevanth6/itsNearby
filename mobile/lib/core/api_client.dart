import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'faults/app_exits.dart' show releaseShape;
import 'faults/fault_reporter.dart';
import 'faults/fault_steps.dart';

/// Local-development API, reached from the Android emulator through 10.0.2.2.
const developmentApiBaseUrl = 'http://10.0.2.2:5080';

/// API base URL, set at build time with `--dart-define=API_BASE_URL=...`.
const apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: developmentApiBaseUrl);

/// Local-development web site (`pnpm dev`), reached from the Android emulator through 10.0.2.2.
const developmentWebBaseUrl = 'http://10.0.2.2:3000';

/// Web site base URL, for the pages the app opens in the browser (the legal texts, LEG-04), set at
/// build time with `--dart-define=WEB_BASE_URL=...`.
const webBaseUrl = String.fromEnvironment('WEB_BASE_URL', defaultValue: developmentWebBaseUrl);

/// Local-development store for claim files (the compose MinIO), reached from the emulator through
/// `adb reverse tcp:9000 tcp:9000`: the upload URL is signed for its host (design ST-054 §9.8).
const developmentEvidenceUploadOrigin = 'http://localhost:9000';

/// The one store a claim file may be PUT to (security S-9, ST-053 S-31), set at build time with
/// `--dart-define=EVIDENCE_UPLOAD_ORIGIN=https://...`.
const evidenceUploadOrigin = String.fromEnvironment(
  'EVIDENCE_UPLOAD_ORIGIN',
  defaultValue: developmentEvidenceUploadOrigin,
);

/// Whether the app reports its faults to our API (ST-088, DEC-118), with
/// `--dart-define=FAULT_REPORTS=on`. Off by default: an installed app can't be changed in a day,
/// so it stays off until the lawyer has answered on consent (launch readiness C5).
const faultReports = String.fromEnvironment('FAULT_REPORTS');
const faultReportsOn = 'on';

/// The full git commit the app is built from, for its fault reports:
/// `--dart-define=APP_RELEASE=...`.
const appRelease = String.fromEnvironment('APP_RELEASE');

const _connectTimeout = Duration(seconds: 5);
const _receiveTimeout = Duration(seconds: 10);

const _maxAutomaticRetries = 2;
const _retryBackoffStep = Duration(seconds: 1);
const _serverErrorStatus = 500;
const _unavailableStatus = 503;

/// Release builds must use an HTTPS API, web site and evidence store; otherwise they would
/// silently call a developer machine or send traffic in clear text (architect review ST-005,
/// CS-17, NFR-08 TLS everywhere). One that reports faults must say which build it is.
void ensureReleaseConfiguration({
  required bool isReleaseBuild,
  String apiUrl = apiBaseUrl,
  String webUrl = webBaseUrl,
  String uploadOrigin = evidenceUploadOrigin,
  String reports = faultReports,
  String release = appRelease,
}) {
  if (!isReleaseBuild) return;
  for (final (name, url) in [
    ('API_BASE_URL', apiUrl),
    ('WEB_BASE_URL', webUrl),
    ('EVIDENCE_UPLOAD_ORIGIN', uploadOrigin),
  ]) {
    if (Uri.tryParse(url)?.scheme != 'https') {
      throw StateError('Release build needs --dart-define=$name=https://... (got "$url")');
    }
  }
  if (reports == faultReportsOn && !releaseShape.hasMatch(release)) {
    throw StateError('FAULT_REPORTS=on needs --dart-define=APP_RELEASE=<full commit>');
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
    // A 503 is a refusal that names its wait (DEC-025 item 2): never asked again on its own.
    DioExceptionType.badResponse => switch (error.response?.statusCode ?? 0) {
      _unavailableStatus => false,
      final status => status >= _serverErrorStatus,
    },
    _ => false,
  };
}

final dioProvider = Provider<Dio>((ref) {
  final dio = Dio(
    BaseOptions(
      baseUrl: apiBaseUrl,
      connectTimeout: _connectTimeout,
      receiveTimeout: _receiveTimeout,
    ),
  );
  if (ref.watch(faultReporterProvider) case final reporter?) {
    dio.interceptors.add(FaultCallInterceptor(reporter.steps));
  }
  ref.onDispose(dio.close);
  return dio;
});

/// A category as listed by API-20.6, named in the requested language.
class Category {
  const Category({
    required this.id,
    required this.slug,
    required this.name,
    this.cluster,
    this.hasChildren = false,
  });

  factory Category.fromJson(Map<String, dynamic> json) => Category(
    id: json['id'] as String,
    slug: json['slug'] as String,
    name: json['name'] as String,
    cluster: json['cluster'] as String?,
    hasChildren: json['hasChildren'] as bool? ?? false,
  );

  final String id;
  final String slug;
  final String name;

  /// The cluster code (DEC-010); null for a category outside every cluster.
  final String? cluster;

  /// Whether choosing it opens its sub-categories rather than Results (DEC-011).
  final bool hasChildren;
}

/// A category cluster (DEC-010), named in the requested language.
class Cluster {
  const Cluster({required this.code, required this.name});

  factory Cluster.fromJson(Map<String, dynamic> json) =>
      Cluster(code: json['code'] as String, name: json['name'] as String);

  final String code;
  final String name;
}

/// DEC-010: a search within categories is 1–60 UTF-16 code units; the API refuses a longer one.
const maxCategoryQueryLength = 60;

/// API-20.6 filters: at most one of [cluster] and [parentId]; [q] may be narrowed by [cluster].
/// A record, so equal queries share one cached request.
typedef CategoryQuery = ({String languageCode, String? cluster, String? parentId, String? q});

/// GET /v1/categories (API-20.6): root categories, a cluster's roots, a category's children, or a
/// search within categories. Replaced by an OpenAPI-generated client later (ARC-07.5).
/// Auto-disposed: every search text is its own key, so kept lists would grow for the whole session
/// (CS-42). The clusters below are few and stay cached.
final categoriesProvider = FutureProvider.autoDispose.family<List<Category>, CategoryQuery>((
  ref,
  query,
) async {
  final response = await ref
      .watch(dioProvider)
      .get<Map<String, dynamic>>(
        '/v1/categories',
        queryParameters: {
          'lang': query.languageCode,
          'cluster': ?query.cluster,
          'parentId': ?query.parentId,
          'q': ?query.q,
        },
      );
  return itemsOf(response, Category.fromJson);
});

/// GET /v1/category-clusters (DEC-010): the clusters that have categories, or with [shortcuts]
/// only the home's shortcuts in their admin-chosen order (DEC-011).
typedef ClusterQuery = ({String languageCode, bool shortcuts});

final clustersProvider = FutureProvider.family<List<Cluster>, ClusterQuery>((ref, query) async {
  final response = await ref
      .watch(dioProvider)
      .get<Map<String, dynamic>>(
        '/v1/category-clusters',
        queryParameters: {'lang': query.languageCode, if (query.shortcuts) 'shortcuts': 'true'},
      );
  return itemsOf(response, Cluster.fromJson);
});

/// The `items` of a list answer; none when the body has no list.
List<T> itemsOf<T>(
  Response<Map<String, dynamic>> response,
  T Function(Map<String, dynamic> json) parse,
) {
  final items = response.data?['items'] as List<dynamic>? ?? const [];
  return [for (final item in items) parse(item as Map<String, dynamic>)];
}
