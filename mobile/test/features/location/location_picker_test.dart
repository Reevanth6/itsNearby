import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator/geolocator.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/features/customer/location/location_picker_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/location.dart';
import '../../support/location_app.dart';
import '../../support/test_app.dart';

// SCR-MC-02 location picker on the phone (ST-024), with no map (ADR-13).

Finder get _searchField => find.widgetWithText(TextField, 'Search for an area');

bool _hasFocus(WidgetTester tester, Finder field) =>
    tester.widget<TextField>(field).focusNode!.hasFocus;

void main() {
  group('use current location (LOC-01.1, D029)', () {
    testWidgets('asks only on the tap, takes one fix, and checks its region rounded (LOC-01.4)', (
      tester,
    ) async {
      final app = await LocationApp.open(tester);
      await app.openPicker();
      expect(app.geolocator.calls, isEmpty);

      await app.useCurrentLocation();

      expect(app.geolocator.calls, [
        'isLocationServiceEnabled',
        'checkPermission',
        'requestPermission',
        'getCurrentPosition',
      ]);
      final reverse = app.requestsTo('/v1/geocode/reverse').single;
      expect(reverse.queryParameters, {'lat': 12.935, 'lon': 77.624, 'lang': 'en'});
      expect(find.byType(LocationPickerScreen), findsNothing);
      expect(app.chipText, 'Current location');
      final kept = app.kept.lastUsed! as CurrentChoice;
      expect(kept.point, const GeoPoint(12.935, 77.624));
      expect(kept.localityId, 'loc-1');
      expect(kept.isInServiceRegion, isTrue);
      expect(kept.chosenAt, locationNow);
    });

    testWidgets('names a fix worse than 1 km "Approximate location" (LOC-01.4)', (tester) async {
      final app = await LocationApp.open(tester);
      app.geolocator.fix = () => positionAt(12.97, 77.59, accuracy: 2000);
      await app.openPicker();

      await app.useCurrentLocation();

      expect(app.chipText, 'Approximate location');
    });

    testWidgets('uses a fix outside Bengaluru, saying so (LOC-01.6)', (tester) async {
      final app = await LocationApp.open(tester);
      app.reverse = {'localityId': null, 'localityName': null, 'isInServiceRegion': false};
      await app.openPicker();

      await app.useCurrentLocation();

      expect(app.chipText, 'Current location');
      expect(find.text('PeekNear currently covers Bengaluru.'), findsOneWidget);
    });

    testWidgets('uses a fix whose region could not be checked, with no notice', (tester) async {
      final app = await LocationApp.open(tester);
      app.reverse = problem(503, 'unavailable');
      await app.openPicker();

      await app.useCurrentLocation();

      expect(app.chipText, 'Current location');
      expect(find.text('PeekNear currently covers Bengaluru.'), findsNothing);
      expect((app.kept.lastUsed! as CurrentChoice).isInServiceRegion, isNull);
    });

    testWidgets('reports an answer it could not read, and still uses the fix', (tester) async {
      final app = await LocationApp.open(tester);
      app.reverse = {'localityId': null};
      await app.openPicker();

      await app.useCurrentLocation();

      expect(tester.takeException(), isA<FormatException>());
      expect(app.chipText, 'Current location');
      expect((app.kept.lastUsed! as CurrentChoice).isInServiceRegion, isNull);
    });

    testWidgets('shows it is locating, with the button off until the fix comes', (tester) async {
      final app = await LocationApp.open(tester);
      final fix = Completer<Position>();
      app.geolocator.fix = () => fix.future;
      await app.openPicker();

      await tester.tap(find.text('Use current location'));
      await tester.pump();

      expect(find.text('Getting your location…'), findsOneWidget);
      final button = find.ancestor(
        of: find.text('Use current location'),
        matching: find.byWidgetPredicate((widget) => widget is ButtonStyleButton),
      );
      expect(tester.widget<ButtonStyleButton>(button).onPressed, isNull);

      fix.complete(positionAt(12.97, 77.59));
      await tester.pumpAndSettle();
      expect(app.chipText, 'Current location');
    });

    for (final (what, setUp, settings) in <(String, void Function(FakeGeolocator), String)>[
      (
        'a refusal',
        (geolocator) => geolocator.answerToPrompt = LocationPermission.denied,
        'openAppSettings',
      ),
      (
        'a refusal for good',
        (geolocator) => geolocator.permission = LocationPermission.deniedForever,
        'openAppSettings',
      ),
      (
        'location off for the phone',
        (geolocator) => geolocator.isServiceEnabled = false,
        'openLocationSettings',
      ),
    ]) {
      testWidgets('after $what, says so, offers the settings and focuses the area search '
          '(LOC-01.2)', (tester) async {
        final app = await LocationApp.open(tester);
        setUp(app.geolocator);
        await app.openPicker();

        await app.useCurrentLocation();

        expect(find.text('Location is off. Choose an area instead.'), findsOneWidget);
        expect(_hasFocus(tester, _searchField), isTrue);
        await app.tap(find.widgetWithText(TextButton, 'Open settings'));
        expect(app.geolocator.calls.last, settings);
        expect(find.byType(LocationPickerScreen), findsOneWidget);
        expect(app.store.writes, isEmpty);
      });
    }

    testWidgets('with no fix in time, says so without the settings (SCR-MC-02)', (tester) async {
      final app = await LocationApp.open(tester);
      app.geolocator
        ..permission = LocationPermission.whileInUse
        ..fix = () => throw TimeoutException('fix');
      await app.openPicker();

      await app.useCurrentLocation();

      expect(find.text("Couldn't get location. Choose an area instead."), findsOneWidget);
      expect(find.text('Open settings'), findsNothing);
      expect(_hasFocus(tester, _searchField), isTrue);
    });

    testWidgets('reports any other failure, saying it could not get a location', (tester) async {
      final app = await LocationApp.open(tester);
      app.geolocator
        ..permission = LocationPermission.whileInUse
        ..fix = () => throw PlatformException(code: 'ERROR_UPDATING_LOCATION');
      await app.openPicker();

      await app.useCurrentLocation();

      expect(tester.takeException(), isA<PlatformException>());
      expect(find.text("Couldn't get location. Choose an area instead."), findsOneWidget);
    });

    testWidgets('tries again after a failure, clearing it', (tester) async {
      final app = await LocationApp.open(tester);
      app.geolocator.answerToPrompt = LocationPermission.denied;
      await app.openPicker();
      await app.useCurrentLocation();

      app.geolocator.answerToPrompt = LocationPermission.whileInUse;
      await app.useCurrentLocation();

      expect(app.chipText, 'Current location');
    });

    for (final (what, fails) in [('fix', false), ('failure', true)]) {
      testWidgets('drops a $what that comes after the picker closed', (tester) async {
        final app = await LocationApp.open(tester);
        final fix = Completer<Position>();
        app.geolocator.fix = () => fix.future;
        await app.openPicker();
        await tester.tap(find.text('Use current location'));
        await tester.pump();

        await tester.pageBack();
        await tester.pumpAndSettle();
        fails ? fix.completeError(TimeoutException('fix')) : fix.complete(positionAt(12.97, 77.59));
        await tester.pumpAndSettle();

        expect(app.chipText, 'Choose your area');
        expect(app.requestsTo('/v1/geocode/reverse'), isEmpty);
        expect(app.store.writes, isEmpty);
      });
    }

    testWidgets('drops a region that comes after the picker closed', (tester) async {
      final app = await LocationApp.open(tester);
      final region = Completer<Object?>();
      app.reverse = region.future;
      await app.openPicker();
      await tester.tap(find.text('Use current location'));
      await tester.pump();

      await tester.pageBack();
      await tester.pumpAndSettle();
      region.complete({
        'localityId': 'loc-1',
        'localityName': 'Koramangala',
        'isInServiceRegion': true,
      });
      await tester.pumpAndSettle();

      expect(app.chipText, 'Choose your area');
      expect(app.store.writes, isEmpty);
      // Closing the picker cancelled the lookup it started (CS-41).
      expect(app.requestsTo('/v1/geocode/reverse').single.cancelToken!.isCancelled, isTrue);
    });
  });

  group('area search (LOC-01.5, API-20.7)', () {
    testWidgets('searches from 2 characters once typing pauses, in the app language', (
      tester,
    ) async {
      final app = await LocationApp.open(tester);
      await app.openPicker();

      await app.searchArea('k');
      expect(app.requestsTo('/v1/localities'), isEmpty);

      await tester.enterText(_searchField, 'ko');
      await tester.pump(const Duration(milliseconds: 100));
      await tester.enterText(_searchField, ' kor ');
      await tester.pump(const Duration(milliseconds: 250));
      await tester.pumpAndSettle();

      expect(app.requestsTo('/v1/localities').single.queryParameters, {'q': 'kor', 'lang': 'en'});
    });

    testWidgets('lists areas with the area that tells them apart, and the OSM credit (DEC-014)', (
      tester,
    ) async {
      final app = await LocationApp.open(tester);
      await app.openPicker();

      await app.searchArea('la');

      expect(find.widgetWithText(ListTile, 'Koramangala'), findsOneWidget);
      expect(find.widgetWithText(ListTile, 'Marathahalli'), findsOneWidget);
      expect(find.text('© OpenStreetMap contributors'), findsOneWidget);
    });

    testWidgets('choosing an area closes the picker and keeps it, rounded (LOC-01.8)', (
      tester,
    ) async {
      final app = await LocationApp.open(tester);
      await app.openPicker();
      await app.searchArea('kora');

      await app.tap(find.widgetWithText(ListTile, 'Koramangala'));

      expect(find.byType(LocationPickerScreen), findsNothing);
      expect(app.chipText, 'Near Koramangala');
      final kept = app.kept.lastUsed! as LocalityChoice;
      expect(kept.point, const GeoPoint(12.935, 77.624));
      expect(kept.localityId, 'loc-1');
      expect(app.store.writes, hasLength(1));
    });

    testWidgets('the OSM credit opens its copyright page, or says it could not', (tester) async {
      final launched = <String>[];
      var canOpen = true;
      const channel = MethodChannel('plugins.flutter.io/url_launcher');
      tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(channel, (call) async {
        launched.add((call.arguments as Map<Object?, Object?>)['url']! as String);
        return canOpen;
      });
      addTearDown(
        () => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(channel, null),
      );
      final app = await LocationApp.open(tester);
      await app.openPicker();
      await app.searchArea('kora');

      await app.tap(find.text('© OpenStreetMap contributors'));
      canOpen = false;
      await app.tap(find.text('© OpenStreetMap contributors'));

      expect(launched, [
        'https://www.openstreetmap.org/copyright',
        'https://www.openstreetmap.org/copyright',
      ]);
      expect(find.text(app.strings.genericError), findsOneWidget, reason: 'no browser');
    });

    testWidgets('says when no area matches', (tester) async {
      final app = await LocationApp.open(tester);
      app.localities = {'items': <Object>[]};
      await app.openPicker();

      await app.searchArea('zzz');

      expect(find.text('No areas match “zzz”.'), findsOneWidget);
    });

    testWidgets('shows progress while the areas load', (tester) async {
      final app = await LocationApp.open(tester);
      final answer = Completer<Object?>();
      app.localities = answer.future;
      await app.openPicker();

      await tester.enterText(_searchField, 'kora');
      await tester.pump(const Duration(milliseconds: 250));
      await tester.pump();

      expect(find.byType(LinearProgressIndicator), findsOneWidget);
      answer.complete({'items': <Object>[]});
      await tester.pumpAndSettle();
    });

    testWidgets('a failed search offers the search text instead (SCR-MC-02)', (tester) async {
      final app = await LocationApp.open(tester);
      app.localities = problem(503, 'unavailable');
      await app.openPicker();

      await app.searchArea('kora');

      expect(
        find.text(
          "We couldn't load areas. You can add the area to your search instead, like "
          '“plumber in Jayanagar”.',
        ),
        findsOneWidget,
      );
    });

    testWidgets('cancels a search typed past (CS-42)', (tester) async {
      final app = await LocationApp.open(tester);
      final first = Completer<Object?>();
      app.localities = first.future;
      await app.openPicker();
      await tester.enterText(_searchField, 'kor');
      await tester.pump(const Duration(milliseconds: 250));
      await tester.pump();

      app.localities = {
        'items': [koramangalaJson],
      };
      await app.searchArea('kora');

      final searches = app.requestsTo('/v1/localities');
      expect(searches.map((search) => search.queryParameters['q']), ['kor', 'kora']);
      expect(searches.first.cancelToken!.isCancelled, isTrue);
      expect(find.widgetWithText(ListTile, 'Koramangala'), findsOneWidget);
      first.complete({'items': <Object>[]});
    });

    testWidgets('takes at most 60 UTF-16 code units, as the API does', (tester) async {
      final app = await LocationApp.open(tester);
      await app.openPicker();

      await app.searchArea('ಕ' * 70);

      final field = find.descendant(of: _searchField, matching: find.byType(EditableText));
      expect(tester.widget<EditableText>(field).controller.text, hasLength(60));
    });
  });

  testWidgets('offers no Bengaluru centre to skip to (owner, DEC-016)', (tester) async {
    final app = await LocationApp.open(tester);
    await app.openPicker();

    expect(find.textContaining('Bengaluru centre'), findsNothing);
    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(app.chipText, 'Choose your area');
    expect(app.store.writes, isEmpty);
  });

  testWidgets('speaks Kannada, asking for areas in Kannada (NFR-11)', (tester) async {
    final app = await LocationApp.open(tester, locale: const Locale('kn'));
    await app.openPicker();

    expect(find.widgetWithText(AppBar, app.strings.locationPicker), findsOneWidget);
    await tester.enterText(find.widgetWithText(TextField, app.strings.locationSearch), 'ಕೋರ');
    await tester.pump(const Duration(milliseconds: 250));
    await tester.pumpAndSettle();

    expect(app.requestsTo('/v1/localities').single.queryParameters, {'q': 'ಕೋರ', 'lang': 'kn'});
  });
}
