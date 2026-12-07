import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../error_reporting.dart';
import 'location.dart';
import 'saved_places.dart';
import 'stored_location.dart';

/// Where the chosen location and the saved places are kept on this phone (LOC-01.8: mobile secure
/// storage, schema-versioned; LOC-02 for guests).
abstract interface class LocationStore {
  Future<String?> read();

  Future<void> write(String kept);
}

/// The Android Keystore and the iOS Keychain, through flutter_secure_storage, like the session.
class SecureLocationStore implements LocationStore {
  const SecureLocationStore([this._storage = const FlutterSecureStorage()]);

  static const key = 'itsnearby.location';

  final FlutterSecureStorage _storage;

  @override
  Future<String?> read() => _storage.read(key: key);

  @override
  Future<void> write(String kept) => _storage.write(key: key, value: kept);
}

final locationStoreProvider = Provider<LocationStore>((ref) => const SecureLocationStore());

/// What this phone remembers about location, and the user's choices since the app started.
/// Kept for the whole run: the choice made this session is held here only (LOC-01.9).
final locationProvider = AsyncNotifierProvider<LocationNotifier, StoredLocation>(
  LocationNotifier.new,
);

class LocationNotifier extends AsyncNotifier<StoredLocation> {
  /// Writes run one after another, so an older state can never overwrite a newer one (CS-45).
  Future<void> _writes = Future.value();

  @override
  Future<StoredLocation> build() async {
    try {
      return StoredLocation.decode(await ref.read(locationStoreProvider).read());
    } on Object catch (error, stack) {
      // An unreadable store (the Keystore key was reset, a missing plugin) starts afresh, so the
      // chip and picker still work (LOC-01.3); the next choice replaces it.
      reportError(error, stack, 'while reading the kept location');
      return StoredLocation.nothing;
    }
  }

  /// The user chose where to search from (LOC-01.8): kept as last used.
  void choose(Choice choice) {
    final current = state.requireValue;
    _update(
      StoredLocation(lastUsed: choice, isChosenThisSession: true, savedPlaces: current.savedPlaces),
    );
  }

  /// Saves [place] unless [savePlaceProblem] finds one, which is returned and nothing is saved;
  /// Home or Work replaces the one saved before.
  SavePlaceProblem? savePlace(SavedPlace place) {
    final places = state.requireValue.savedPlaces;
    final problem = savePlaceProblem(places, place.name.label, place.name.customName ?? '');
    if (problem == null) _withPlaces(withPlace(places, place));
    return problem;
  }

  void removePlace(String id) => _withPlaces([
    for (final place in state.requireValue.savedPlaces)
      if (place.id != id) place,
  ]);

  void _withPlaces(List<SavedPlace> places) {
    final current = state.requireValue;
    _update(
      StoredLocation(
        lastUsed: current.lastUsed,
        isChosenThisSession: current.isChosenThisSession,
        savedPlaces: places,
      ),
    );
  }

  void _update(StoredLocation next) {
    state = AsyncData(next);
    // The store is read now: a write still queued when the app closes must not touch `ref`.
    final store = ref.read(locationStoreProvider);
    final kept = next.encode();
    _writes = _writes.then((_) => _write(store, kept));
  }

  static Future<void> _write(LocationStore store, String kept) async {
    try {
      await store.write(kept);
    } on Object catch (error, stack) {
      // Any failure, so the queue goes on to the next write. The choice still holds until the app
      // closes; the next start shows what was kept before.
      reportError(error, stack, 'while keeping the location');
    }
  }
}
