import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator/geolocator.dart';
import 'package:itsnearby/core/location/current_location.dart';
import 'package:itsnearby/core/location/device_location.dart';
import 'package:itsnearby/core/location/location.dart';

import '../../support/location.dart';
import '../../support/location_app.dart' show nearSarjapuraJson;
import '../../support/test_app.dart';

// "Use current location" as a whole (LOC-01.1, LOC-01.6): the fix, then its region.

final _now = DateTime.utc(2026, 12, 7, 10);

Future<CurrentChoice> _choose(FakeHttpAdapter adapter, {CancelToken? cancelToken}) =>
    currentLocationChoice(
      fakeDio(adapter),
      languageCode: 'kn',
      clock: () => _now,
      cancelToken: cancelToken ?? CancelToken(),
    );

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  test('is the rounded fix with its locality and region, chosen now', () async {
    useFakeGeolocator();
    final adapter = FakeHttpAdapter(
      body: {'localityId': 'loc-1', 'localityName': 'Koramangala', 'isInServiceRegion': true},
    );

    final choice = await _choose(adapter);

    expect(adapter.requests.single.queryParameters, {'lat': 12.935, 'lon': 77.624, 'lang': 'kn'});
    expect(choice.point, const GeoPoint(12.935, 77.624));
    expect(choice.localityId, 'loc-1');
    expect(choice.isInServiceRegion, isTrue);
    expect(choice.isApproximate, isFalse);
    expect(choice.chosenAt, _now);
  });

  test('outside Bengaluru, comes with the nearest area that is served (ST-119)', () async {
    useFakeGeolocator();
    final adapter = FakeHttpAdapter(
      body: {
        'localityId': null,
        'localityName': null,
        'isInServiceRegion': false,
        'nearestServedArea': nearSarjapuraJson,
      },
    );

    final choice = await _choose(adapter);

    expect(choice.isInServiceRegion, isFalse);
    expect(choice.nearestServedArea!.locality.name, 'Sarjapura');
    expect(choice.nearestServedArea!.distanceKm, 14);
  });

  test('keeps a fix whose region the API could not tell, as unknown (LOC-02.1)', () async {
    useFakeGeolocator();
    final reported = collectReportedErrors();

    final choice = await _choose(FakeHttpAdapter(statusCode: 503, body: null));

    expect(choice.isInServiceRegion, isNull);
    expect(choice.localityId, isNull);
    expect(reported, isEmpty, reason: 'the API has its own telemetry');
  });

  test('reports an answer it could not read, keeping the region unknown', () async {
    useFakeGeolocator();
    final reported = collectReportedErrors();

    final choice = await _choose(FakeHttpAdapter(body: {'localityId': null}));

    expect(choice.isInServiceRegion, isNull);
    expect('${reported.single.context}', 'while reading the reverse geocoding answer');
  });

  test('asks no region once the picker has closed', () async {
    useFakeGeolocator();
    final adapter = FakeHttpAdapter();

    final choice = await _choose(adapter, cancelToken: CancelToken()..cancel());

    expect(adapter.requests, isEmpty);
    expect(choice.isInServiceRegion, isNull);
  });

  test('lets the fix\'s failure through, asking no region', () async {
    useFakeGeolocator().answerToPrompt = LocationPermission.denied;
    final adapter = FakeHttpAdapter();

    await expectLater(_choose(adapter), throwsA(isA<FixError>()));
    expect(adapter.requests, isEmpty);
  });
}
