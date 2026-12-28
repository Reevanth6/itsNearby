import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/search/nearby.dart';
import 'package:itsnearby/core/search/search_page.dart';

import '../../features/results/results_test_app.dart';
import '../../support/test_app.dart';

// API-20.5 `GET /v1/discovery/home` (ENG-01, ST-119).

const _query = (point: GeoPoint(12.935_24, 77.624_48), languageCode: 'en');

Future<List<ResultCard>?> _nearby(Object? answer) {
  final container = testContainer(FakeHttpAdapter()..nearbyAnswer = (_) => answer);
  addTearDown(container.dispose);
  final subscription = container.listen(nearbyProvider(_query), (_, _) {});
  addTearDown(subscription.close);
  return container.read(nearbyProvider(_query).future);
}

void main() {
  test('sends the point to 3 decimals (LOC-01.4)', () async {
    final adapter = FakeHttpAdapter();
    final container = testContainer(adapter);
    addTearDown(container.dispose);
    final subscription = container.listen(nearbyProvider(_query), (_, _) {});
    addTearDown(subscription.close);

    expect(await container.read(nearbyProvider(_query).future), isEmpty);

    expect(adapter.requests.single.queryParameters, {
      'lat': '12.935',
      'lon': '77.624',
      'lang': 'en',
    });
  });

  test('leaves out a card of another shape, and reports it (CS-17)', () async {
    final reported = collectReportedErrors();

    final cards = await _nearby({
      'nearby': [
        {'resultKind': 'PROVIDER'},
        resultCard(1, kind: 'PROVIDER'),
      ],
    });

    expect(cards!.single.title, 'Shop 1');
    expect('${reported.single.exception}', contains('1'));
  });

  test('is nothing when every card has another shape, never "none"', () async {
    collectReportedErrors();

    expect(
      await _nearby({
        'nearby': [
          {'resultKind': 'PROVIDER'},
        ],
      }),
      isNull,
    );
  });

  test('is nothing when the API fails, which it reports itself', () async {
    final reported = collectReportedErrors();

    expect(await _nearby(problem(503, 'dependency_unavailable')), isNull);
    expect(await _nearby(const FakeResponse.page(200, '<html></html>')), isNull);

    expect(reported, isEmpty);
  });

  test('is nothing for an answer of another shape, and reports it', () async {
    final reported = collectReportedErrors();

    expect(await _nearby({'nearby': 'none'}), isNull);

    expect('${reported.single.context}', 'while reading the businesses nearby');
  });
}
