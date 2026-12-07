import 'dart:async';

import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/features/customer/location/location_picker_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/location.dart';
import '../../support/location_app.dart';

// SCR-MC-02 `LocationChip` on the home (ST-024): it always names where searches start from
// (LOC-01.9), and nothing asks for location until the user taps "Use current location" (LOC-01.1).

void main() {
  testWidgets(
    'a first start shows the Bengaluru centre with its banner, asking nothing (LOC-01.3)',
    (tester) async {
      final app = await LocationApp.open(tester);

      expect(app.chipText, 'Bengaluru centre');
      expect(find.text('Showing results around Bengaluru —'), findsOneWidget);
      expect(app.geolocator.calls, isEmpty, reason: 'LOC-01.1: no prompt at start');
      expect(app.requestsTo('/v1/geocode/reverse'), isEmpty);

      await app.tap(find.widgetWithText(TextButton, 'set your area'));
      expect(find.byType(LocationPickerScreen), findsOneWidget);
    },
  );

  testWidgets('is read as its text, then what it sets, and is 48 dp tall (NFR-11.1)', (
    tester,
  ) async {
    final app = await LocationApp.open(tester);

    expect(find.bySemanticsLabel('Bengaluru centre, search location'), findsOneWidget);
    expect(tester.getSize(app.chip).height, greaterThanOrEqualTo(48));
  });

  testWidgets('says Bengaluru and opens nothing until the kept location is read', (tester) async {
    final read = Completer<void>();
    final app = await LocationApp.open(
      tester,
      kept: keptLocation(lastUsed: koramangala),
      heldRead: read,
    );

    expect(app.chipText, 'Bengaluru');
    expect(tester.widget<TextButton>(app.chip).onPressed, isNull);
    expect(find.text('Showing results around Bengaluru —'), findsNothing);

    read.complete();
    await tester.pumpAndSettle();
    expect(app.chipText, 'Koramangala · last used');
  });

  testWidgets('a later start shows the last used area, with no prompt or banner (LOC-01.8)', (
    tester,
  ) async {
    final app = await LocationApp.open(tester, kept: keptLocation(lastUsed: koramangala));

    expect(app.chipText, 'Koramangala · last used');
    expect(find.text('Showing results around Bengaluru —'), findsNothing);
    expect(find.text('Location may have changed – update?'), findsNothing);
    expect(app.geolocator.calls, isEmpty);
  });

  for (final (what, lastUsed, text) in [
    ('a fix', fixHoursAgo(2), 'Current location · last used'),
    (
      'a fix worse than 1 km',
      fixHoursAgo(2, isApproximate: true),
      'Approximate location · last used',
    ),
    (
      'Home',
      SavedChoice.from(savedPlace('home', const PlaceName.home()), chosenAt: locationNow),
      'Home · last used',
    ),
    (
      'an Other place',
      SavedChoice.from(savedPlace('gym', const PlaceName.other('Gym')), chosenAt: locationNow),
      'Gym · last used',
    ),
    ('the chosen centre', CentreChoice(chosenAt: locationNow), 'Bengaluru centre · last used'),
  ]) {
    testWidgets('names $what by its source (LOC-01.9)', (tester) async {
      final app = await LocationApp.open(tester, kept: keptLocation(lastUsed: lastUsed));

      expect(app.chipText, text);
      expect(find.text('Showing results around Bengaluru —'), findsNothing);
    });
  }

  testWidgets('asks to update a fix older than 24 h, never on its own (LOC-01.8)', (tester) async {
    final app = await LocationApp.open(tester, kept: keptLocation(lastUsed: fixHoursAgo(25)));

    expect(app.chipText, 'Current location · last used');
    expect(app.geolocator.calls, isEmpty);

    await app.tap(find.widgetWithText(TextButton, 'Location may have changed – update?'));
    expect(find.byType(LocationPickerScreen), findsOneWidget);
  });

  testWidgets(
    'says itsNearby covers Bengaluru for a fix outside, still searching from it (LOC-01.6)',
    (tester) async {
      final app = await LocationApp.open(
        tester,
        kept: keptLocation(lastUsed: fixHoursAgo(1, isInServiceRegion: false)),
      );

      expect(app.chipText, 'Current location · last used');
      expect(find.text('itsNearby currently covers Bengaluru.'), findsOneWidget);
    },
  );

  testWidgets('says nothing about the region of a fix it could not check', (tester) async {
    await LocationApp.open(
      tester,
      kept: keptLocation(lastUsed: fixHoursAgo(1, isInServiceRegion: null)),
    );

    expect(find.text('itsNearby currently covers Bengaluru.'), findsNothing);
  });

  testWidgets('a Keystore that refuses the read is reported, and the app starts afresh', (
    tester,
  ) async {
    final read = Completer<void>();
    final app = await LocationApp.open(
      tester,
      kept: keptLocation(lastUsed: koramangala),
      heldRead: read,
    );
    app.store.readFailure = keystoreRefused();

    read.complete();
    await tester.pumpAndSettle();

    expect(tester.takeException(), isA<PlatformException>());
    expect(app.chipText, 'Bengaluru centre');
  });

  testWidgets('speaks Kannada (NFR-11)', (tester) async {
    final app = await LocationApp.open(
      tester,
      kept: keptLocation(lastUsed: fixHoursAgo(1)),
      locale: const Locale('kn'),
    );

    expect(app.chipText, app.strings.locationLastUsed(app.strings.locationCurrent));
    expect(
      find.bySemanticsLabel('${app.chipText}, ${app.strings.locationChipHint}'),
      findsOneWidget,
    );
  });
}
