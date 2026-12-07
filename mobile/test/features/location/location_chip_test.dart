import 'dart:async';

import 'package:flutter/semantics.dart' show LocaleStringAttribute;
import 'package:flutter/services.dart' show MethodChannel, PlatformException;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/features/customer/location/location_picker_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/location.dart';
import '../../support/location_app.dart';

// SCR-MC-02 `LocationChip` on the home (ST-024): it always names where searches start from
// (LOC-01.9), and nothing asks for location until the user taps "Use current location" (LOC-01.1).
// There is no default origin: with nothing chosen it shows the IP's area, or asks (DEC-016).

void main() {
  testWidgets(
    'a first start with no area known asks for one, prompting nothing (DEC-016, LOC-01.1)',
    (tester) async {
      final app = await LocationApp.open(tester);

      expect(app.chipText, 'Choose your area');
      expect(find.textContaining('Bengaluru centre'), findsNothing);
      expect(find.textContaining('Showing results around'), findsNothing);
      expect(app.geolocator.calls, isEmpty, reason: 'LOC-01.1: no prompt at start');
      expect(app.requestsTo('/v1/geocode/reverse'), isEmpty);

      await app.tap(app.chip);
      expect(find.byType(LocationPickerScreen), findsOneWidget);
    },
  );

  testWidgets('is read as its text, then what it sets, and is 48 dp tall (NFR-11.1)', (
    tester,
  ) async {
    final app = await LocationApp.open(tester);

    expect(find.bySemanticsLabel('Choose your area, search location'), findsOneWidget);
    expect(tester.getSize(app.chip).height, greaterThanOrEqualTo(48));
  });

  testWidgets(
    "names the IP's area with its DB-IP credit while nothing is chosen (LOC-01.7, DEC-016)",
    (tester) async {
      final app = await LocationApp.open(tester, approximate: richmondTownByIp);

      expect(app.chipText, 'Approximate area: Richmond Town · Change');
      // The licence's English wording is marked English for a Kannada screen reader (NFR-11).
      final credit = tester.getSemantics(find.text('IP Geolocation by DB-IP')).getSemanticsData();
      expect(credit.attributedLabel.string, 'IP Geolocation by DB-IP');
      expect(
        credit.attributedLabel.attributes.single,
        isA<LocaleStringAttribute>().having(
          (english) => english.locale,
          'locale',
          const Locale('en'),
        ),
      );
      final lookup = app.requestsTo('/v1/geocode/approximate-area').single;
      expect(lookup.queryParameters, {'lang': 'en'});
      // Never tied to an account or a device: no bearer token, no device id (DEC-016, LOC-01.7).
      final headers = lookup.headers.keys.map((name) => name.toLowerCase());
      expect(headers, isNot(contains('authorization')));
      expect(headers, isNot(contains('x-device-id')));
      expect(app.geolocator.calls, isEmpty, reason: 'LOC-01.1: the IP needs no prompt');
      // Never kept: it is looked up again at the next start (LOC-01.7).
      expect(app.store.writes, isEmpty);
    },
  );

  testWidgets('the DB-IP credit opens its page', (tester) async {
    final launched = <String>[];
    const channel = MethodChannel('plugins.flutter.io/url_launcher');
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(channel, (call) async {
      launched.add((call.arguments as Map<Object?, Object?>)['url']! as String);
      return true;
    });
    addTearDown(
      () => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(channel, null),
    );
    final app = await LocationApp.open(tester, approximate: richmondTownByIp);

    await app.tap(find.text('IP Geolocation by DB-IP'));

    expect(launched, ['https://db-ip.com']);
  });

  testWidgets('shows no credit when the API gives none (its development fake)', (tester) async {
    final app = await LocationApp.open(
      tester,
      approximate: const {'locality': richmondTownJson, 'attribution': null},
    );

    expect(app.chipText, 'Approximate area: Richmond Town · Change');
    expect(find.textContaining('DB-IP'), findsNothing);
  });

  testWidgets("says Bengaluru while the IP's area is on its way, and still opens the picker", (
    tester,
  ) async {
    final answer = Completer<Object?>();
    final app = await LocationApp.open(tester, approximate: answer.future);

    expect(app.chipText, 'Bengaluru');
    await app.tap(app.chip);
    expect(find.byType(LocationPickerScreen), findsOneWidget);

    answer.complete(richmondTownByIp);
    await tester.pumpAndSettle();
  });

  testWidgets(
    "a choice replaces the IP's area, and a lookup still on its way is cancelled (DEC-016)",
    (tester) async {
      final answer = Completer<Object?>();
      final app = await LocationApp.open(tester, approximate: answer.future);
      await app.openPicker();

      await app.searchArea('kora');
      await app.tap(find.widgetWithText(ListTile, 'Koramangala'));

      expect(app.chipText, 'Koramangala');
      expect(
        app.requestsTo('/v1/geocode/approximate-area').single.cancelToken!.isCancelled,
        isTrue,
      );
      answer.complete(richmondTownByIp);
      await tester.pumpAndSettle();
      expect(app.chipText, 'Koramangala');
    },
  );

  testWidgets('says Bengaluru and opens nothing until the kept location is read', (tester) async {
    final read = Completer<void>();
    final app = await LocationApp.open(
      tester,
      kept: keptLocation(lastUsed: koramangala),
      heldRead: read,
    );

    expect(app.chipText, 'Bengaluru');
    expect(tester.widget<TextButton>(app.chip).onPressed, isNull);

    read.complete();
    await tester.pumpAndSettle();
    expect(app.chipText, 'Koramangala · last used');
  });

  testWidgets('a later start shows the last used area, with no prompt or banner (LOC-01.8)', (
    tester,
  ) async {
    final app = await LocationApp.open(tester, kept: keptLocation(lastUsed: koramangala));

    expect(app.chipText, 'Koramangala · last used');
    expect(find.text('Location may have changed – update?'), findsNothing);
    expect(app.geolocator.calls, isEmpty);
    // LOC-01.7: the IP is asked only while nothing is chosen or remembered.
    expect(app.requestsTo('/v1/geocode/approximate-area'), isEmpty);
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
      savedPlace('home', const PlaceName.home()).toChoice(chosenAt: locationNow),
      'Home · last used',
    ),
    (
      'an Other place',
      savedPlace('gym', const PlaceName.other('Gym')).toChoice(chosenAt: locationNow),
      'Gym · last used',
    ),
  ]) {
    testWidgets('names $what by its source (LOC-01.9)', (tester) async {
      final app = await LocationApp.open(tester, kept: keptLocation(lastUsed: lastUsed));

      expect(app.chipText, text);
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
    expect(app.chipText, 'Choose your area');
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

  testWidgets("asks for the IP's area in Kannada on a Kannada phone", (tester) async {
    final app = await LocationApp.open(
      tester,
      locale: const Locale('kn'),
      approximate: richmondTownByIp,
    );

    expect(app.chipText, app.strings.locationApproximateArea('Richmond Town'));
    expect(app.requestsTo('/v1/geocode/approximate-area').single.queryParameters, {'lang': 'kn'});
  });
}
