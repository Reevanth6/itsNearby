import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/location/saved_places.dart';
import 'package:itsnearby/features/customer/location/location_picker_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/location_app.dart';

// LOC-02 for guests on the phone (ST-024): places kept on this phone, chosen without changing the
// others (AC-LOC-02). Synced places are ST-072.

Finder get _nameField => find.widgetWithText(TextField, 'Name');

/// The picker over [kept], Koramangala last used unless [lastUsed] says otherwise.
Future<LocationApp> _openPicker(
  WidgetTester tester, {
  List<SavedPlace> places = const [],
  Choice? lastUsed,
}) async {
  final app = await LocationApp.open(
    tester,
    kept: keptLocation(lastUsed: lastUsed ?? koramangala, savedPlaces: places),
  );
  await app.openPicker();
  return app;
}

/// Saves the current origin as [label], naming an Other place [name].
Future<void> _save(LocationApp app, String label, [String name = '']) async {
  // The segment itself: the whole button's centre is Work.
  await app.tap(
    find.descendant(
      of: find.byType(SegmentedButton<SavedLocationLabel>),
      matching: find.text(label),
    ),
  );
  if (label == 'Other') await app.tester.enterText(_nameField, name);
  await app.tap(find.widgetWithText(FilledButton, 'Save place'));
}

List<SavedPlace> _others(int count) => [
  for (var n = 0; n < count; n++) savedPlace('place-$n', PlaceName.other('Place $n')),
];

void main() {
  testWidgets('saves the chosen area as Home and lists it with its area (LOC-02.1)', (
    tester,
  ) async {
    final app = await _openPicker(tester);
    expect(find.text('Save Koramangala as'), findsOneWidget);

    await _save(app, 'Home');

    expect(find.text('Saved “Home”.'), findsOneWidget);
    final saved = app.kept.savedPlaces.single;
    expect(saved.name.label, SavedLocationLabel.home);
    expect(saved.point, koramangala.point);
    expect(saved.localityId, 'loc-1');
    expect(saved.localityName, 'Koramangala');
    expect(saved.id, matches(RegExp(r'^[0-9a-f]{32}$')));
    expect(find.widgetWithText(ListTile, 'Koramangala'), findsOneWidget);
  });

  testWidgets('saves a fix inside Bengaluru with no area', (tester) async {
    final app = await _openPicker(tester, lastUsed: fixHoursAgo(1));
    expect(find.text('Save Current location as'), findsOneWidget);

    await _save(app, 'Work');

    expect(app.kept.savedPlaces.single.localityName, isNull);
    expect(find.text('Saved “Work”.'), findsOneWidget);
  });

  for (final (what, lastUsed) in [
    ('a fix outside Bengaluru', fixHoursAgo(1, isInServiceRegion: false)),
    ('a fix whose region is unknown', fixHoursAgo(1, isInServiceRegion: null)),
    ('the centre', CentreChoice(chosenAt: locationNow)),
    ('a saved place', savedPlace('home', const PlaceName.home()).toChoice(chosenAt: locationNow)),
  ]) {
    testWidgets('offers no saving for $what (LOC-02.1)', (tester) async {
      await _openPicker(tester, lastUsed: lastUsed);

      expect(find.text('Save place'), findsNothing);
      expect(find.text('Saved places'), findsNothing);
    });
  }

  testWidgets('an Other place needs a name, trimmed and kept as typed', (tester) async {
    final app = await _openPicker(tester);

    await _save(app, 'Other', '   ');
    expect(find.text('Enter a name for this place.'), findsOneWidget);
    expect(app.store.writes, isEmpty);

    await app.tester.enterText(_nameField, '  Gym ');
    await app.tap(find.widgetWithText(FilledButton, 'Save place'));

    expect(app.kept.savedPlaces.single.name.customName, 'Gym');
    expect(find.text('Saved “Gym”.'), findsOneWidget);
    final field = find.descendant(of: _nameField, matching: find.byType(EditableText));
    expect(tester.widget<EditableText>(field).controller.text, isEmpty);
  });

  testWidgets('refuses a name another place has, whatever its case', (tester) async {
    final app = await _openPicker(
      tester,
      places: [savedPlace('gym', const PlaceName.other('Gym'))],
    );

    await _save(app, 'Other', 'gym');

    expect(find.text('You already have a place called “gym”.'), findsOneWidget);
    expect(app.store.writes, isEmpty);
  });

  testWidgets('keeps at most 10 places', (tester) async {
    final app = await _openPicker(tester, places: _others(10));

    await _save(app, 'Work');

    expect(find.text('You can save up to 10 places. Remove one to add another.'), findsOneWidget);
    expect(app.store.writes, isEmpty);
  });

  testWidgets('Home replaces the Home saved before, even at the limit', (tester) async {
    final app = await _openPicker(
      tester,
      places: [savedPlace('home', const PlaceName.home()), ..._others(9)],
    );

    await _save(app, 'Home');

    expect(app.kept.savedPlaces, hasLength(10));
    expect(app.kept.savedPlaces.last.localityName, 'Koramangala');
  });

  testWidgets('a name is at most 30 UTF-16 code units, as it is checked when read back', (
    tester,
  ) async {
    final app = await _openPicker(tester);

    await _save(app, 'Other', 'ಕ' * 40);

    expect(app.kept.savedPlaces.single.name.customName, 'ಕ' * 30);
  });

  testWidgets('choosing a saved place uses it and leaves the others as they are (AC-LOC-02)', (
    tester,
  ) async {
    final home = savedPlace('home', const PlaceName.home());
    final gym = savedPlace('gym', const PlaceName.other('Gym'), localityName: null);
    final app = await _openPicker(tester, places: [home, gym]);

    await app.tap(find.widgetWithText(ListTile, 'Gym'));

    expect(find.byType(LocationPickerScreen), findsNothing);
    expect(app.chipText, 'Gym');
    final kept = app.kept;
    expect((kept.lastUsed! as SavedChoice).place.customName, 'Gym');
    expect(kept.lastUsed!.point, gym.point);
    expect(kept.savedPlaces.map((place) => place.id), ['home', 'gym']);
  });

  testWidgets('removes a place, keeping the others', (tester) async {
    final app = await _openPicker(
      tester,
      places: [
        savedPlace('home', const PlaceName.home()),
        savedPlace('gym', const PlaceName.other('Gym')),
      ],
    );

    await app.tap(find.byTooltip('Remove Home'));

    expect(find.widgetWithText(ListTile, 'Home'), findsNothing);
    expect(app.kept.savedPlaces.single.id, 'gym');
    expect(app.kept.lastUsed, isA<LocalityChoice>());
  });

  testWidgets('lists places saved before, even with nothing to save now', (tester) async {
    await _openPicker(
      tester,
      lastUsed: CentreChoice(chosenAt: locationNow),
      places: [savedPlace('home', const PlaceName.home())],
    );

    expect(find.text('Saved places'), findsOneWidget);
    expect(find.widgetWithText(ListTile, 'Home'), findsOneWidget);
    expect(find.text('Save place'), findsNothing);
  });

  testWidgets('speaks Kannada (NFR-11)', (tester) async {
    final app = await LocationApp.open(
      tester,
      kept: keptLocation(lastUsed: koramangala),
      locale: const Locale('kn'),
    );
    await app.openPicker();

    await app.tap(find.widgetWithText(FilledButton, app.strings.locationSave));

    expect(find.text(app.strings.locationSavedPlace(app.strings.locationHome)), findsOneWidget);
  });
}
