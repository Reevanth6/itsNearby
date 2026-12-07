import 'dart:async';
import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/location/location_store.dart';
import 'package:itsnearby/core/location/saved_places.dart';
import 'package:itsnearby/core/location/stored_location.dart';

import '../../support/location.dart';
import '../../support/test_app.dart';

// The chosen location and the saved places kept on the phone (LOC-01.8, LOC-02 for guests).

const _channel = MethodChannel('plugins.it_nomads.com/flutter_secure_storage');

final _chosenAt = DateTime.utc(2026, 12, 7, 9);

final _koramangala = LocalityChoice(
  point: const GeoPoint(12.935, 77.624),
  localityId: '0193a000-0000-7000-8000-000000000001',
  chosenAt: _chosenAt,
  label: 'Koramangala',
);

final _indiranagar = LocalityChoice(
  point: const GeoPoint(12.978, 77.641),
  localityId: '0193a000-0000-7000-8000-000000000002',
  chosenAt: _chosenAt,
  label: 'Indiranagar',
);

SavedPlace _place(String id, PlaceName name) => SavedPlace(
  id: id,
  name: name,
  point: const GeoPoint(12.912, 77.638),
  localityId: null,
  localityName: 'HSR Layout',
);

String _kept({Choice? lastUsed, List<SavedPlace> savedPlaces = const []}) => StoredLocation(
  lastUsed: lastUsed,
  isChosenThisSession: false,
  savedPlaces: savedPlaces,
).encode();

/// The notifier over [store], read once the kept location is loaded.
Future<ProviderContainer> _loaded(FakeLocationStore store) async {
  final container = ProviderContainer(overrides: [locationStoreProvider.overrideWithValue(store)]);
  addTearDown(container.dispose);
  await container.read(locationProvider.future);
  return container;
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  test('is kept in secure storage under its own key, like the session (LOC-01.8)', () async {
    final values = <String, String>{};
    final messenger = TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
    messenger.setMockMethodCallHandler(_channel, (call) async {
      final arguments = call.arguments as Map<Object?, Object?>;
      final key = arguments['key']! as String;
      return switch (call.method) {
        'write' => values[key] = arguments['value']! as String,
        _ => values[key],
      };
    });
    addTearDown(() => messenger.setMockMethodCallHandler(_channel, null));
    const store = SecureLocationStore();

    expect(await store.read(), isNull);
    await store.write('{"version":1}');

    expect(values, {'itsnearby.location': '{"version":1}'});
    expect(await store.read(), '{"version":1}');
  });

  test('a later app start reads what was kept as last used', () async {
    final container = await _loaded(FakeLocationStore(kept: _kept(lastUsed: _koramangala)));

    final stored = container.read(locationProvider).requireValue;
    expect((stored.lastUsed! as LocalityChoice).label, 'Koramangala');
    expect(stored.isChosenThisSession, isFalse);
  });

  test('a store the Keystore refuses to read is reported and starts afresh', () async {
    final reported = collectReportedErrors();
    final container = await _loaded(FakeLocationStore()..readFailure = keystoreRefused());

    expect(container.read(locationProvider).requireValue.lastUsed, isNull);
    expect(reported.single.exception, isA<PlatformException>());
    expect('${reported.single.context}', 'while reading the kept location');
  });

  test(
    'any other failure to read is reported too, so the chip and picker still work (LOC-01.3)',
    () async {
      final reported = collectReportedErrors();
      final container = await _loaded(
        FakeLocationStore()..readFailure = MissingPluginException('no secure storage'),
      );

      expect(container.read(locationProvider).requireValue.lastUsed, isNull);
      expect(reported.single.exception, isA<MissingPluginException>());
    },
  );

  test('a choice is used at once, marked as made this session, and kept', () async {
    final store = FakeLocationStore(
      kept: _kept(savedPlaces: [_place('home', const PlaceName.home())]),
    );
    final container = await _loaded(store);

    container.read(locationProvider.notifier).choose(_koramangala);

    final stored = container.read(locationProvider).requireValue;
    expect(stored.lastUsed, same(_koramangala));
    expect(stored.isChosenThisSession, isTrue);
    expect(stored.savedPlaces.single.id, 'home');
    await pumpEventQueue();
    final kept = StoredLocation.decode(store.writes.single);
    expect((kept.lastUsed! as LocalityChoice).label, 'Koramangala');
    expect(kept.savedPlaces.single.id, 'home');
  });

  test('saving a place keeps it, and leaves the chosen origin as it is (AC-LOC-02)', () async {
    final store = FakeLocationStore(kept: _kept(lastUsed: _koramangala));
    final container = await _loaded(store);

    final problem = container
        .read(locationProvider.notifier)
        .savePlace(_place('gym', const PlaceName.other('Gym')));

    expect(problem, isNull);
    final stored = container.read(locationProvider).requireValue;
    expect(stored.savedPlaces.single.name.customName, 'Gym');
    expect(stored.lastUsed, isA<LocalityChoice>());
    await pumpEventQueue();
    expect(StoredLocation.decode(store.writes.single).savedPlaces.single.id, 'gym');
  });

  test('a place that breaks LOC-02.1 is refused with its problem, and nothing is kept', () async {
    final gym = _place('gym', const PlaceName.other('Gym'));
    final store = FakeLocationStore(kept: _kept(savedPlaces: [gym]));
    final container = await _loaded(store);
    final notifier = container.read(locationProvider.notifier);

    expect(
      notifier.savePlace(_place('gym-2', const PlaceName.other('GYM'))),
      SavePlaceProblem.nameTaken,
    );
    expect(
      notifier.savePlace(_place('blank', const PlaceName.other(''))),
      SavePlaceProblem.nameRequired,
    );

    expect(container.read(locationProvider).requireValue.savedPlaces.single.id, 'gym');
    await pumpEventQueue();
    expect(store.writes, isEmpty);
  });

  test('Home replaces the Home saved before', () async {
    final store = FakeLocationStore(
      kept: _kept(savedPlaces: [_place('home-1', const PlaceName.home())]),
    );
    final container = await _loaded(store);

    container.read(locationProvider.notifier).savePlace(_place('home-2', const PlaceName.home()));

    expect(container.read(locationProvider).requireValue.savedPlaces.single.id, 'home-2');
  });

  test('removing a place keeps the others and the chosen origin', () async {
    final home = _place('home', const PlaceName.home());
    final gym = _place('gym', const PlaceName.other('Gym'));
    final store = FakeLocationStore(
      kept: _kept(lastUsed: _koramangala, savedPlaces: [home, gym]),
    );
    final container = await _loaded(store);

    container.read(locationProvider.notifier).removePlace('home');

    final stored = container.read(locationProvider).requireValue;
    expect(stored.savedPlaces.single.id, 'gym');
    expect(stored.lastUsed, isA<LocalityChoice>());
    await pumpEventQueue();
    expect(StoredLocation.decode(store.writes.single).savedPlaces.single.id, 'gym');
  });

  test('writes are kept in the order they were made, so an older one never wins (CS-45)', () async {
    final held = Completer<void>();
    final store = FakeLocationStore()..heldWrite = held;
    final container = await _loaded(store);
    final notifier = container.read(locationProvider.notifier);

    notifier.choose(_koramangala);
    notifier.choose(_indiranagar);
    await pumpEventQueue();
    expect(store.writes, isEmpty);
    held.complete();
    await pumpEventQueue();

    final labels = [
      for (final kept in store.writes)
        (StoredLocation.decode(kept).lastUsed! as LocalityChoice).label,
    ];
    expect(labels, ['Koramangala', 'Indiranagar']);
    expect(jsonDecode(store.kept!), containsPair('version', 1));
  });

  test('a write still queued when the app closes is kept', () async {
    final held = Completer<void>();
    final store = FakeLocationStore()..heldWrite = held;
    final container = await _loaded(store);

    container.read(locationProvider.notifier).choose(_koramangala);
    container.dispose();
    held.complete();
    await pumpEventQueue();

    expect(store.writes, hasLength(1));
  });

  test('a write the Keystore refuses is reported; the choice holds until the app closes', () async {
    final reported = collectReportedErrors();
    final store = FakeLocationStore()..writeFailure = keystoreRefused();
    final container = await _loaded(store);
    final notifier = container.read(locationProvider.notifier);

    notifier.choose(_koramangala);
    await pumpEventQueue();
    store.writeFailure = null;
    notifier.choose(_indiranagar);
    await pumpEventQueue();

    expect(container.read(locationProvider).requireValue.lastUsed, same(_indiranagar));
    expect('${reported.single.context}', 'while keeping the location');
    expect(store.writes, hasLength(1));
  });

  test(
    'a write that fails any other way is reported, and later writes still run (CS-48)',
    () async {
      final reported = collectReportedErrors();
      final store = FakeLocationStore()..writeFailure = MissingPluginException('no secure storage');
      final container = await _loaded(store);
      final notifier = container.read(locationProvider.notifier);

      notifier.choose(_koramangala);
      await pumpEventQueue();
      store.writeFailure = null;
      notifier.choose(_indiranagar);
      await pumpEventQueue();

      expect(reported.single.exception, isA<MissingPluginException>());
      expect(
        (StoredLocation.decode(store.writes.single).lastUsed! as LocalityChoice).label,
        'Indiranagar',
      );
    },
  );
}
