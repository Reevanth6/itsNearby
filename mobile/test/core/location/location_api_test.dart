import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/location/location_api.dart';

import '../../support/test_app.dart';

// The location APIs the picker uses: API-20.7 locality search and API-20.8 reverse geocoding.

const _koramangala = {
  'id': 'loc-1',
  'name': 'Koramangala',
  'centroid': {'lat': 12.935, 'lon': 77.624},
  'area': null,
};

const _vinayakaLayout = {
  'id': 'loc-2',
  'name': 'Vinayaka Layout',
  'centroid': {'lat': 12.95, 'lon': 77.7},
  'area': 'Marathahalli',
};

void main() {
  test('searches localities by text and language, best first (API-20.7)', () async {
    final adapter = FakeHttpAdapter(
      body: {
        'items': [_koramangala, _vinayakaLayout],
      },
    );
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    // Listened to, as the picker does: an unwatched search is dropped at once.
    final search = container.listen(
      localitiesProvider((text: 'kora', languageCode: 'kn')).future,
      (_, _) {},
    );
    final localities = await search.read();

    expect(adapter.requests.single.path, '/v1/localities');
    expect(adapter.requests.single.queryParameters, {'q': 'kora', 'lang': 'kn'});
    expect(localities.map((locality) => locality.name), ['Koramangala', 'Vinayaka Layout']);
    expect(localities.first.area, isNull);
    expect(localities.last.area, 'Marathahalli');
    expect(localities.last.centroid, const GeoPoint(12.95, 77.7));
  });

  test('cancels a search no one waits for any more (CS-42)', () async {
    final answer = Completer<Object?>();
    final adapter = FakeHttpAdapter(respond: (_) => answer.future);
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    final subscription = container.listen(
      localitiesProvider((text: 'kora', languageCode: 'en')),
      (_, _) {},
    );
    await pumpEventQueue();
    expect(adapter.requests.single.cancelToken!.isCancelled, isFalse);
    subscription.close();
    await pumpEventQueue();

    expect(adapter.requests.single.cancelToken!.isCancelled, isTrue);
    answer.complete({'items': <Object>[]});
  });

  test('reverse geocodes a rounded fix in the page language (API-20.8)', () async {
    final adapter = FakeHttpAdapter(
      body: {'localityId': 'loc-1', 'isInServiceRegion': true, 'localityName': 'Koramangala'},
    );

    final answer = await reverseGeocode(fakeDio(adapter), const GeoPoint(12.935, 77.624), 'kn');

    expect(adapter.requests.single.path, '/v1/geocode/reverse');
    expect(adapter.requests.single.queryParameters, {'lat': 12.935, 'lon': 77.624, 'lang': 'kn'});
    expect(answer, (localityId: 'loc-1', isInServiceRegion: true));
  });

  test('a fix outside Bengaluru has no locality (LOC-01.6)', () async {
    final adapter = FakeHttpAdapter(body: {'localityId': null, 'isInServiceRegion': false});

    final answer = await reverseGeocode(fakeDio(adapter), const GeoPoint(12.3, 76.6), 'en');

    expect(answer, (localityId: null, isInServiceRegion: false));
  });

  test('an empty or unexpected answer throws, for the caller to treat as unknown', () async {
    final empty = FakeHttpAdapter(respond: (_) => const FakeResponse(204));
    final unexpected = FakeHttpAdapter(body: {'localityId': null});

    await expectLater(
      reverseGeocode(fakeDio(empty), const GeoPoint(12.9, 77.6), 'en'),
      throwsA(isA<TypeError>()),
    );
    await expectLater(
      reverseGeocode(fakeDio(unexpected), const GeoPoint(12.9, 77.6), 'en'),
      throwsA(isA<TypeError>()),
    );
  });
}
