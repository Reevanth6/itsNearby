import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/location/location_api.dart';

import '../../support/test_app.dart';

// The location APIs the chip and picker use: API-20.7 locality search, API-20.8 reverse
// geocoding and the approximate area from the IP (LOC-01.7, DEC-016).

const _koramangala = {
  'id': 'loc-1',
  'name': 'Koramangala',
  'centroid': {'lat': 12.935, 'lon': 77.624},
  'area': null,
};

/// The fake API answering the approximate-area lookup with [answer].
FakeHttpAdapter _answering(FutureOr<Object?> answer) =>
    FakeHttpAdapter()..approximateAreaAnswer = answer;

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
    expect(answer, (localityId: 'loc-1', isInServiceRegion: true, nearestServedArea: null));
  });

  test('a fix outside Bengaluru has no locality (LOC-01.6)', () async {
    final adapter = FakeHttpAdapter(
      body: {
        'localityId': null,
        'localityName': null,
        'isInServiceRegion': false,
        'nearestServedArea': null,
      },
    );

    final answer = await reverseGeocode(fakeDio(adapter), const GeoPoint(12.3, 76.6), 'en');

    expect(answer, (localityId: null, isInServiceRegion: false, nearestServedArea: null));
  });

  test('a fix just outside comes with the nearest area that is served (ST-119)', () async {
    final adapter = FakeHttpAdapter(
      body: {
        'localityId': null,
        'localityName': null,
        'isInServiceRegion': false,
        'nearestServedArea': {'locality': _koramangala, 'distanceKm': 14},
      },
    );

    final answer = await reverseGeocode(fakeDio(adapter), const GeoPoint(12.741, 77.825), 'en');

    final nearest = answer.nearestServedArea!;
    expect((nearest.locality.id, nearest.locality.name), ('loc-1', 'Koramangala'));
    expect(nearest.locality.centroid, const GeoPoint(12.935, 77.624));
    expect(nearest.distanceKm, 14);
  });

  for (final (shape, answer) in [
    ('an empty answer', null),
    ('no region', {'localityId': null, 'localityName': null}),
    ('no locality name', {'localityId': null, 'isInServiceRegion': false}),
    (
      "a locality id that isn't text",
      {'localityId': 7, 'localityName': null, 'isInServiceRegion': true},
    ),
    (
      'a nearest area without its locality',
      {
        'localityId': null,
        'localityName': null,
        'isInServiceRegion': false,
        'nearestServedArea': {'distanceKm': 14},
      },
    ),
    (
      'a nearest area without its point',
      {
        'localityId': null,
        'localityName': null,
        'isInServiceRegion': false,
        'nearestServedArea': {
          'locality': {..._koramangala, 'centroid': null},
          'distanceKm': 14,
        },
      },
    ),
  ]) {
    test('$shape throws, for the caller to treat as unknown (CS-17)', () async {
      final adapter = FakeHttpAdapter(respond: (_) => answer ?? const FakeResponse(204));

      await expectLater(
        reverseGeocode(fakeDio(adapter), const GeoPoint(12.9, 77.6), 'en'),
        throwsA(isA<FormatException>()),
      );
    });
  }

  group('the approximate area from the IP (LOC-01.7, owner DEC-016)', () {
    Future<ApproximateArea?> approximateArea(FakeHttpAdapter adapter, {String language = 'en'}) {
      final container = testContainer(adapter);
      addTearDown(container.dispose);
      // Listened to, as the chip does: an unwatched lookup is dropped at once.
      return container.listen(approximateAreaProvider(language).future, (_, _) {}).read();
    }

    test('is the nearest suburb or town, in the app language, with the credit', () async {
      final adapter = _answering({
        'locality': _koramangala,
        'attribution': 'IP Geolocation by DB-IP',
      });

      final area = await approximateArea(adapter, language: 'kn');

      expect(adapter.requests.single.path, '/v1/geocode/approximate-area');
      expect(adapter.requests.single.queryParameters, {'lang': 'kn'});
      expect(area!.locality.name, 'Koramangala');
      expect(area.locality.centroid, const GeoPoint(12.935, 77.624));
      expect(area.attribution, 'IP Geolocation by DB-IP');
    });

    test('has no credit when the API gives none (its development fake)', () async {
      final adapter = _answering({'locality': _koramangala, 'attribution': null});

      expect((await approximateArea(adapter))!.attribution, isNull);
    });

    for (final (what, adapter) in [
      ('an IP outside Bengaluru or unknown', _answering({'locality': null, 'attribution': null})),
      ('a failed lookup', FakeHttpAdapter(statusCode: 503)),
    ]) {
      test('is nothing for $what, reporting nothing', () async {
        final reported = collectReportedErrors();

        expect(await approximateArea(adapter), isNull);
        expect(reported, isEmpty);
      });
    }

    for (final (what, answer) in <(String, Object?)>[
      (
        'a locality with no centroid',
        {
          'locality': {'id': 'loc-1', 'name': 'Koramangala', 'centroid': null},
          'attribution': null,
        },
      ),
      ('a locality that is not an object', {'locality': 'Koramangala', 'attribution': null}),
      ('an answer with no locality', {'attribution': null}),
      ('an attribution that is not text', {'locality': _koramangala, 'attribution': 7}),
      ('an empty answer', const FakeResponse(204)),
    ]) {
      test('reports $what, and is nothing (CS-17)', () async {
        final reported = collectReportedErrors();

        expect(await approximateArea(_answering(answer)), isNull);
        expect(reported.single.exception, isFormatException);
      });
    }

    test('cancels the lookup once nothing waits for it (CS-41)', () async {
      final answer = Completer<Object?>();
      final adapter = _answering(answer.future);
      final container = testContainer(adapter);
      addTearDown(container.dispose);

      final subscription = container.listen(approximateAreaProvider('en'), (_, _) {});
      await pumpEventQueue();
      subscription.close();
      await pumpEventQueue();

      expect(adapter.requests.single.cancelToken!.isCancelled, isTrue);
      answer.complete({'locality': null, 'attribution': null});
    });
  });
}
