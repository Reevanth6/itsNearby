import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/location/saved_places.dart';
import 'package:itsnearby/core/location/stored_location.dart';
import 'package:itsnearby/features/customer/location/locality_search.dart';
import 'package:itsnearby/features/customer/location/location_chip.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import 'location.dart';
import 'test_app.dart';

// The app opened on the home with the location chip (ST-024), its API answers and the phone's
// location faked.

final locationNow = DateTime.utc(2026, 12, 7, 10);

const koramangalaJson = {
  'id': 'loc-1',
  'name': 'Koramangala',
  'centroid': {'lat': 12.935_24, 'lon': 77.624_48},
  'area': null,
};

const richmondTownJson = {
  'id': 'loc-9',
  'name': 'Richmond Town',
  'centroid': {'lat': 12.963_42, 'lon': 77.600_11},
  'area': null,
};

/// The approximate area's answer for an IP in Bengaluru (LOC-01.7).
const richmondTownByIp = {'locality': richmondTownJson, 'attribution': 'IP Geolocation by DB-IP'};

const vinayakaLayoutJson = {
  'id': 'loc-2',
  'name': 'Vinayaka Layout',
  'centroid': {'lat': 12.95, 'lon': 77.7},
  'area': 'Marathahalli',
};

/// What API-20.8 answers for a fix in Hosur, outside Bengaluru (ST-119).
const nearSarjapuraJson = {
  'locality': {
    'id': 'loc-7',
    'name': 'Sarjapura',
    'centroid': {'lat': 12.860_64, 'lon': 77.785_93},
    'area': null,
  },
  'distanceKm': 14,
};

final koramangala = LocalityChoice(
  point: const GeoPoint(12.935, 77.624),
  localityId: 'loc-1',
  chosenAt: locationNow.subtract(const Duration(days: 3)),
  label: 'Koramangala',
);

CurrentChoice fixHoursAgo(
  int hours, {
  bool? isInServiceRegion = true,
  bool isApproximate = false,
  ServedArea? nearestServedArea,
}) => CurrentChoice(
  point: const GeoPoint(12.97, 77.59),
  localityId: null,
  chosenAt: locationNow.subtract(Duration(hours: hours)),
  isApproximate: isApproximate,
  isInServiceRegion: isInServiceRegion,
  nearestServedArea: nearestServedArea,
);

SavedPlace savedPlace(String id, PlaceName name, {String? localityName = 'HSR Layout'}) =>
    SavedPlace(
      id: id,
      name: name,
      point: const GeoPoint(12.912, 77.638),
      localityId: null,
      localityName: localityName,
    );

/// What an earlier app start left on the phone.
String keptLocation({Choice? lastUsed, List<SavedPlace> savedPlaces = const []}) => StoredLocation(
  lastUsed: lastUsed,
  isChosenThisSession: false,
  savedPlaces: savedPlaces,
).encode();

class LocationApp {
  LocationApp._(this.tester, this.adapter, this.store, this.geolocator, this.strings);

  final WidgetTester tester;
  final FakeHttpAdapter adapter;
  final FakeLocationStore store;
  final FakeGeolocator geolocator;
  final AppLocalizations strings;

  /// API-20.7's answer: a body, a [FakeResponse], or a future of either to hold it back.
  FutureOr<Object?> localities = {
    'items': [koramangalaJson, vinayakaLayoutJson],
  };

  /// API-20.8's answer, as [localities].
  FutureOr<Object?> reverse = {
    'localityId': 'loc-1',
    'localityName': 'Koramangala',
    'isInServiceRegion': true,
  };

  /// The home, with [kept] as what an earlier start left; [heldRead] holds the reading back. The
  /// IP's [approximate] area is unknown unless given, so the chip asks for an area (DEC-016).
  static Future<LocationApp> open(
    WidgetTester tester, {
    String? kept,
    Locale locale = const Locale('en'),
    Completer<void>? heldRead,
    FutureOr<Object?> approximate = const {'locality': null, 'attribution': null},
  }) async {
    final store = FakeLocationStore(kept: kept)..heldRead = heldRead;
    late final LocationApp app;
    final adapter = FakeHttpAdapter(respond: (request) => app._answer(request))
      ..approximateAreaAnswer = approximate;
    app = LocationApp._(
      tester,
      adapter,
      store,
      useFakeGeolocator(),
      lookupAppLocalizations(locale),
    );
    final container = testContainer(adapter, locationStore: store, clock: () => locationNow);
    addTearDown(container.dispose);
    await pumpApp(tester, container, locale: locale);
    return app;
  }

  FutureOr<Object?> _answer(RequestOptions request) => switch (request.path) {
    '/v1/localities' => localities,
    '/v1/geocode/reverse' => reverse,
    _ => const {'items': <Object>[]},
  };

  List<RequestOptions> requestsTo(String path) => [
    for (final request in adapter.requests)
      if (request.path == path) request,
  ];

  /// The button that changes the area, or asks for one.
  Finder get chip => find.descendant(of: find.byType(AreaLine), matching: find.byType(TextButton));

  /// What the home says of the area; the button's own words while there is none.
  String get chipText => tester
      .widget<Text>(find.descendant(of: find.byType(AreaLine), matching: find.byType(Text)).first)
      .data!;

  /// What the phone keeps now.
  StoredLocation get kept => StoredLocation.decode(store.kept);

  Future<void> openPicker() async {
    await tester.tap(chip);
    await tester.pumpAndSettle();
  }

  /// Scrolls [target] into view first: the picker is longer than the test screen.
  Future<void> tap(Finder target) async {
    await tester.ensureVisible(target);
    await tester.pumpAndSettle();
    await tester.tap(target);
    await tester.pumpAndSettle();
  }

  Future<void> useCurrentLocation() => tap(find.text(strings.locationUseCurrent));

  /// Types into the area search and waits out the debounce and the answer.
  Future<void> searchArea(String text) async {
    await tester.enterText(find.widgetWithText(TextField, strings.locationSearch), text);
    await tester.pump(localitySearchDebounce);
    await tester.pumpAndSettle();
  }
}
