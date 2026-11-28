import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';

import '../support/test_app.dart';

void main() {
  test('default client points at the configured base URL with timeouts', () {
    final container = ProviderContainer();
    addTearDown(container.dispose);

    final options = container.read(dioProvider).options;

    expect(options.baseUrl, apiBaseUrl);
    expect(options.connectTimeout, const Duration(seconds: 5));
    expect(options.receiveTimeout, const Duration(seconds: 10));
  });

  test('categories are requested in the given language and parsed (API-20.6)', () async {
    final adapter = FakeHttpAdapter(
      body: {
        'items': [
          {'id': 'c1', 'slug': 'plumbing', 'name': 'ಕೊಳಾಯಿ', 'kind': 'SERVICE'},
        ],
      },
    );
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    final categories = await container.read(categoriesProvider('kn').future);

    expect(adapter.requests.single.path, '/v1/categories');
    expect(adapter.requests.single.queryParameters, {'lang': 'kn'});
    expect(categories.single.id, 'c1');
    expect(categories.single.slug, 'plumbing');
    expect(categories.single.name, 'ಕೊಳಾಯಿ');
  });

  test('a response without items yields no categories', () async {
    final container = testContainer(FakeHttpAdapter(body: {'unexpected': true}));
    addTearDown(container.dispose);

    expect(await container.read(categoriesProvider('en').future), isEmpty);
  });

  test('an empty response body yields no categories', () async {
    final container = testContainer(FakeHttpAdapter(body: null));
    addTearDown(container.dispose);

    expect(await container.read(categoriesProvider('en').future), isEmpty);
  });

  test('a server error surfaces as an error', () async {
    final container = testContainer(FakeHttpAdapter(statusCode: 503));
    addTearDown(container.dispose);

    await expectLater(
      container.read(categoriesProvider('en').future),
      throwsA(isA<DioException>()),
    );
  });
}
