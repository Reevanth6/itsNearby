import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show ProviderListenable;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';

import '../support/test_app.dart';

void main() {
  group('release configuration (CS-17, NFR-08)', () {
    const httpsApi = 'https://api.itsnearby.example';
    const httpsWeb = 'https://itsnearby.example';
    const httpsStore = 'https://media.itsnearby.example';

    for (final (description, apiUrl) in [
      ('the development default', developmentApiBaseUrl),
      ('plain http', 'http://api.itsnearby.example'),
      ('an empty value', ''),
    ]) {
      test('a release build with $description for the API refuses to start', () {
        expect(
          () => ensureReleaseConfiguration(
            isReleaseBuild: true,
            apiUrl: apiUrl,
            webUrl: httpsWeb,
            uploadOrigin: httpsStore,
          ),
          throwsA(isA<StateError>().having((e) => e.message, 'message', contains('API_BASE_URL'))),
        );
      });
    }

    for (final (description, webUrl) in [
      ('the development default', developmentWebBaseUrl),
      ('plain http', 'http://itsnearby.example'),
    ]) {
      test(
        'a release build with $description for the web site refuses to start (LEG-04 links)',
        () {
          expect(
            () => ensureReleaseConfiguration(
              isReleaseBuild: true,
              apiUrl: httpsApi,
              webUrl: webUrl,
              uploadOrigin: httpsStore,
            ),
            throwsA(
              isA<StateError>().having((e) => e.message, 'message', contains('WEB_BASE_URL')),
            ),
          );
        },
      );
    }

    for (final (description, uploadOrigin) in [
      ('the development default', developmentEvidenceUploadOrigin),
      ('plain http', 'http://media.itsnearby.example'),
    ]) {
      test('a release build with $description for the evidence store refuses to start (S-9)', () {
        expect(
          () => ensureReleaseConfiguration(
            isReleaseBuild: true,
            apiUrl: httpsApi,
            webUrl: httpsWeb,
            uploadOrigin: uploadOrigin,
          ),
          throwsA(
            isA<StateError>().having(
              (e) => e.message,
              'message',
              contains('EVIDENCE_UPLOAD_ORIGIN'),
            ),
          ),
        );
      });
    }

    test('a build that reports its faults says which commit it is (ST-088)', () {
      void check(String reports, String build) => ensureReleaseConfiguration(
        isReleaseBuild: true,
        apiUrl: httpsApi,
        webUrl: httpsWeb,
        uploadOrigin: httpsStore,
        reports: reports,
        release: build,
      );

      expect(
        () => check('on', ''),
        throwsA(isA<StateError>().having((e) => e.message, 'message', contains('APP_RELEASE'))),
      );
      expect(() => check('on', '0123456789abcdef0123456789abcdef01234567'), returnsNormally);
      expect(() => check('', ''), returnsNormally);
    });

    test('a release build with an HTTPS API, web site and evidence store starts', () {
      expect(
        () => ensureReleaseConfiguration(
          isReleaseBuild: true,
          apiUrl: httpsApi,
          webUrl: httpsWeb,
          uploadOrigin: httpsStore,
        ),
        returnsNormally,
      );
    });

    test('debug builds may use the development API', () {
      expect(() => ensureReleaseConfiguration(isReleaseBuild: false), returnsNormally);
    });
  });

  group('automatic retry policy', () {
    DioException failure(DioExceptionType type, {int? statusCode}) => DioException(
      requestOptions: RequestOptions(path: '/v1/categories'),
      type: type,
      response: statusCode == null
          ? null
          : Response<void>(requestOptions: RequestOptions(), statusCode: statusCode),
    );

    test('transient failures retry twice, after 1 s then 2 s, then give up', () {
      final timeout = failure(DioExceptionType.receiveTimeout);

      expect(appRetryPolicy(0, timeout), const Duration(seconds: 1));
      expect(appRetryPolicy(1, timeout), const Duration(seconds: 2));
      expect(appRetryPolicy(2, timeout), isNull);
    });

    for (final type in [
      DioExceptionType.connectionTimeout,
      DioExceptionType.sendTimeout,
      DioExceptionType.connectionError,
    ]) {
      test('$type is retried', () {
        expect(appRetryPolicy(0, failure(type)), isNotNull);
      });
    }

    test('server errors (5xx) are retried', () {
      expect(appRetryPolicy(0, failure(DioExceptionType.badResponse, statusCode: 500)), isNotNull);
      expect(appRetryPolicy(0, failure(DioExceptionType.badResponse, statusCode: 502)), isNotNull);
    });

    test('a 503 is not: it is a refusal that names its wait (DEC-025 item 2, ST-036)', () {
      expect(appRetryPolicy(0, failure(DioExceptionType.badResponse, statusCode: 503)), isNull);
    });

    test('client errors (4xx) and missing statuses fail at once', () {
      expect(appRetryPolicy(0, failure(DioExceptionType.badResponse, statusCode: 404)), isNull);
      expect(appRetryPolicy(0, failure(DioExceptionType.badResponse)), isNull);
    });

    test('cancelled requests and bad payloads fail at once', () {
      expect(appRetryPolicy(0, failure(DioExceptionType.cancel)), isNull);
      expect(appRetryPolicy(0, TypeError()), isNull);
    });
  });

  test('default client points at the configured base URL with timeouts', () {
    final container = ProviderContainer();
    addTearDown(container.dispose);

    final options = container.read(dioProvider).options;

    expect(options.baseUrl, apiBaseUrl);
    expect(options.connectTimeout, const Duration(seconds: 5));
    expect(options.receiveTimeout, const Duration(seconds: 10));
  });

  test('the default client adds no headers of its own, so the IP lookup carries no account '
      '(DEC-016, LOC-01.7)', () {
    final container = ProviderContainer();
    addTearDown(container.dispose);

    final client = container.read(dioProvider);
    final plainClient = Dio();
    addTearDown(plainClient.close);

    // Only what Dio adds itself. An auth interceptor or default header must skip /v1/geocode/*.
    expect(client.options.headers, plainClient.options.headers);
    final interceptorTypes = client.interceptors.map((it) => it.runtimeType);
    expect(interceptorTypes, plainClient.interceptors.map((it) => it.runtimeType));
  });

  CategoryQuery roots(String languageCode) =>
      (languageCode: languageCode, cluster: null, parentId: null, q: null);

  /// Reads an auto-disposed provider the way a screen does: kept alive while it loads.
  Future<T> readKeptAlive<T>(ProviderContainer container, ProviderListenable<Future<T>> future) {
    final subscription = container.listen(future, (_, _) {});
    addTearDown(subscription.close);
    return subscription.read();
  }

  test('root categories are requested in the given language and parsed (API-20.6)', () async {
    final adapter = FakeHttpAdapter(
      body: {
        'items': [
          {
            'id': 'c1',
            'slug': 'plumbing',
            'name': 'ಕೊಳಾಯಿ',
            'kind': 'SERVICE',
            'cluster': 'HOME_SERVICES',
            'hasChildren': true,
          },
        ],
      },
    );
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    final categories = await readKeptAlive(container, categoriesProvider(roots('kn')).future);

    expect(adapter.requests.single.path, '/v1/categories');
    expect(adapter.requests.single.queryParameters, {'lang': 'kn'});
    final category = categories.single;
    expect(
      (category.id, category.slug, category.name, category.cluster, category.hasChildren),
      ('c1', 'plumbing', 'ಕೊಳಾಯಿ', 'HOME_SERVICES', true),
    );
  });

  test('a category without a cluster or children flag is a leaf outside every cluster', () async {
    final container = testContainer(
      FakeHttpAdapter(
        body: {
          'items': [
            {'id': 'c1', 'slug': 'plumbing', 'name': 'Plumbing'},
          ],
        },
      ),
    );
    addTearDown(container.dispose);

    final category = (await readKeptAlive(
      container,
      categoriesProvider(roots('en')).future,
    )).single;

    expect(category.cluster, isNull);
    expect(category.hasChildren, isFalse);
  });

  test('only the filters that are set are sent', () async {
    final adapter = FakeHttpAdapter();
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    await readKeptAlive(
      container,
      categoriesProvider((languageCode: 'en', cluster: 'HOME_SERVICES', parentId: null, q: 'tap'))
          .future,
    );
    await readKeptAlive(
      container,
      categoriesProvider((languageCode: 'en', cluster: null, parentId: 'p1', q: null)).future,
    );

    expect(adapter.requests.map((request) => request.queryParameters), [
      {'lang': 'en', 'cluster': 'HOME_SERVICES', 'q': 'tap'},
      {'lang': 'en', 'parentId': 'p1'},
    ]);
  });

  test('a category list is dropped once nothing watches it (CS-42)', () async {
    final adapter = FakeHttpAdapter();
    final container = testContainer(adapter);
    addTearDown(container.dispose);
    final subscription = container.listen(categoriesProvider(roots('en')).future, (_, _) {});
    await subscription.read();

    subscription.close();
    await container.pump();

    expect(container.read(categoriesProvider(roots('en')).exists), isFalse);
  });

  test('a response without items yields no categories', () async {
    final container = testContainer(FakeHttpAdapter(body: {'unexpected': true}));
    addTearDown(container.dispose);

    expect(await readKeptAlive(container, categoriesProvider(roots('en')).future), isEmpty);
  });

  test('an empty response body yields no categories', () async {
    final container = testContainer(FakeHttpAdapter(body: null));
    addTearDown(container.dispose);

    expect(await readKeptAlive(container, categoriesProvider(roots('en')).future), isEmpty);
  });

  test('a server error surfaces as an error once the retries are used up', () async {
    final adapter = FakeHttpAdapter(statusCode: 500);
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    await expectLater(
      readKeptAlive(container, categoriesProvider(roots('en')).future),
      throwsA(isA<DioException>()),
    );
    expect(adapter.requests, hasLength(3));
  });

  test('clusters are requested in the given language and parsed (DEC-010)', () async {
    final adapter = FakeHttpAdapter(
      body: {
        'items': [
          {'code': 'HOME_SERVICES', 'name': 'ಗೃಹ ಸೇವೆಗಳು', 'isRestricted': false},
        ],
      },
    );
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    final clusters = await container.read(
      clustersProvider((languageCode: 'kn', shortcuts: false)).future,
    );

    expect(adapter.requests.single.path, '/v1/category-clusters');
    expect(adapter.requests.single.queryParameters, {'lang': 'kn'});
    expect((clusters.single.code, clusters.single.name), ('HOME_SERVICES', 'ಗೃಹ ಸೇವೆಗಳು'));
  });

  test('the home asks for its shortcuts only (DEC-011)', () async {
    final adapter = FakeHttpAdapter();
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    await container.read(clustersProvider((languageCode: 'en', shortcuts: true)).future);

    expect(adapter.requests.single.queryParameters, {'lang': 'en', 'shortcuts': 'true'});
  });
}
