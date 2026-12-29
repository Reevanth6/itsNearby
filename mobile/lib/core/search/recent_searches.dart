import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../api_problem.dart';
import '../clock.dart';
import '../error_reporting.dart';
import '../session.dart';

// Recent searches (ENG-02, DEC-020, SCR-MC-03/04). A guest's stay on this phone, in versioned
// secure storage like the location (ARC-07.2); a signed-in user's are on the server (API-30.7),
// which records them when they search. Merging a guest's into the account on sign-in comes with
// ST-072 (ENG-02.1).

/// How many a guest keeps on this phone (provisional, as the web; the server keeps 50 per account).
const maxGuestRecentSearches = 20;

/// How many the home and the empty search screen show (SCR-MC-03/04).
const recentSearchesShown = 5;

const _historyPath = '/v1/me/search-history';
const _storageVersion = 1;
const _notFoundStatus = 404;

class RecentSearch {
  const RecentSearch({required this.text, required this.searchedAt, this.id});

  final String text;
  final DateTime searchedAt;

  /// The account's record of it (API-30.7); null for one kept on this phone.
  final String? id;
}

/// Where a guest's recent searches are kept on this phone.
abstract interface class RecentSearchStore {
  Future<String?> read();

  Future<void> write(String kept);
}

/// The Android Keystore and the iOS Keychain, through flutter_secure_storage, like the location.
class SecureRecentSearchStore implements RecentSearchStore {
  const SecureRecentSearchStore([this._storage = const FlutterSecureStorage()]);

  static const key = 'itsnearby.recentSearches';

  final FlutterSecureStorage _storage;

  @override
  Future<String?> read() => _storage.read(key: key);

  @override
  Future<void> write(String kept) => _storage.write(key: key, value: kept);
}

final recentSearchStoreProvider = Provider<RecentSearchStore>(
  (ref) => const SecureRecentSearchStore(),
);

/// What a guest's store keeps, as the web keeps it: `{"version": 1, "items": [...]}`.
String encodeRecentSearches(List<RecentSearch> recents) => jsonEncode({
  'version': _storageVersion,
  'items': [
    for (final recent in recents)
      {'text': recent.text, 'searchedAt': recent.searchedAt.toUtc().toIso8601String()},
  ],
});

/// A guest's kept recent searches, newest first; none when nothing or something else is kept. An
/// item that can't be read is skipped rather than losing the others.
List<RecentSearch> decodeRecentSearches(String? kept) {
  if (kept == null) return const [];
  final Object? decoded;
  try {
    decoded = jsonDecode(kept);
  } on FormatException {
    return const [];
  }
  if (decoded is! Map<String, dynamic> || decoded['version'] != _storageVersion) return const [];
  final items = decoded['items'];
  if (items is! List<dynamic>) return const [];
  return [for (final item in items) ?_recentSearchIn(item)].take(maxGuestRecentSearches).toList();
}

RecentSearch? _recentSearchIn(Object? item) {
  if (item is! Map<String, dynamic>) return null;
  final text = item['text'];
  final searchedAt = item['searchedAt'];
  if (text is! String || text.trim().isEmpty || searchedAt is! String) return null;
  final time = DateTime.tryParse(searchedAt);
  return time == null ? null : RecentSearch(text: text, searchedAt: time);
}

/// The text with its spaces collapsed, as the server keeps a search (API-30.7).
String singleSpaced(String text) => text.trim().split(RegExp(r'\s+')).join(' ');

/// The recent searches to show: the account's when signed in (API-30.7), else this phone's.
/// Recents are a convenience, never an error (SCR-MC-04): ones that can't be read show as none.
final recentSearchesProvider = AsyncNotifierProvider<RecentSearchesNotifier, List<RecentSearch>>(
  RecentSearchesNotifier.new,
);

/// The recent searches once read, none until then: the home and the search screen show nothing
/// rather than wait for them.
final recentSearchListProvider = Provider<List<RecentSearch>>(
  (ref) => ref.watch(recentSearchesProvider).value ?? const [],
);

class RecentSearchesNotifier extends AsyncNotifier<List<RecentSearch>> {
  /// Writes run one after another, so an older list can never overwrite a newer one (CS-45).
  Future<void> _writes = Future.value();

  @override
  Future<List<RecentSearch>> build() => switch (ref.watch(sessionProvider.select(_whoseSearches))) {
    // Shown once the stored session has been checked at start.
    (isKnown: false, userId: _) => Future.value(const []),
    (isKnown: true, userId: null) => _readGuestSearches(),
    (isKnown: true, userId: String()) => _readAccountSearches(),
  };

  /// Whose recent searches show: nobody's yet, this phone's, or an account's. A token refresh keeps
  /// the same account, so it reads nothing again (CS-42).
  static ({bool isKnown, String? userId}) _whoseSearches(Session session) => switch (session) {
    // Missing consents: the API answers it as a guest, so it has no account history to show, and
    // the phone's guest searches are not its own (design ST-043 §2.1).
    UnknownSession() || ConsentsMissingSession() => (isKnown: false, userId: null),
    GuestSession() => (isKnown: true, userId: null),
    SignedInSession(:final user) => (isKnown: true, userId: user.id),
  };

  /// Keeps a guest's search on this phone: newest first, once per text whatever its case, spaces
  /// collapsed as the server does (ENG-02, ARC-07.2). A signed-in user's are recorded by the server
  /// when they search (API-30.7), so nothing is kept here for them.
  Future<void> rememberGuestSearch(String text) async {
    await future;
    final searched = singleSpaced(text);
    if (ref.read(sessionProvider) is! GuestSession || searched.isEmpty) return;
    final now = ref.read(clockProvider)();
    _keep(
      [
        RecentSearch(text: searched, searchedAt: now),
        ...state.requireValue.where(
          (recent) => recent.text.toLowerCase() != searched.toLowerCase(),
        ),
      ].take(maxGuestRecentSearches).toList(),
    );
  }

  /// Clears the account's history when signed in (API-30.7 DELETE), else this phone's. An
  /// [ApiProblem] when the account's can't be cleared; the list then stays as it was.
  Future<void> clear() async {
    if (ref.read(sessionProvider) is SignedInSession) {
      await ref.read(sessionProvider.notifier).sendSignedIn('DELETE', _historyPath);
      state = const AsyncData([]);
      return;
    }
    _keep(const []);
  }

  /// Removes one (SCR-MC-03): from the account when it is there (API-30.7), else from this phone.
  /// An [ApiProblem] when the account's can't be removed; the list then stays as it was.
  Future<void> remove(RecentSearch removed) async {
    final id = removed.id;
    if (id == null) return _keep(_without(removed));
    try {
      await ref.read(sessionProvider.notifier).sendSignedIn('DELETE', '$_historyPath/$id');
    } on ApiProblem catch (problem) {
      // Gone already, removed on another device.
      if (problem.status != _notFoundStatus) rethrow;
    }
    state = AsyncData(_without(removed));
  }

  /// The list as it is now, which may have changed while the account's was being removed.
  List<RecentSearch> _without(RecentSearch removed) => [
    ...?state.value?.where((recent) => recent.id != removed.id || recent.text != removed.text),
  ];

  Future<List<RecentSearch>> _readGuestSearches() async {
    try {
      return decodeRecentSearches(await ref.read(recentSearchStoreProvider).read());
    } on Object catch (error, stack) {
      // An unreadable store (the Keystore key was reset, a missing plugin) starts afresh; the next
      // search replaces it.
      reportError(error, stack, 'while reading the recent searches');
      return const [];
    }
  }

  Future<List<RecentSearch>> _readAccountSearches() async {
    try {
      return await ref.read(sessionProvider.notifier).readSignedIn(_historyPath, _historyIn);
    } on Exception {
      // Unreachable or failing: the account's show again next time. An answer it can't read was
      // reported by the session.
      return const [];
    }
  }

  static List<RecentSearch> _historyIn(Map<String, dynamic> json) => [
    for (final item in json['items'] as List<dynamic>)
      RecentSearch(
        text: (item as Map<String, dynamic>)['queryText'] as String,
        searchedAt: DateTime.parse(item['searchedAt'] as String),
        id: item['id'] as String,
      ),
  ];

  /// A guest's list from now on, kept on this phone after the writes before it.
  void _keep(List<RecentSearch> recents) {
    state = AsyncData(recents);
    // The store is read now: a write still queued when the app closes must not touch `ref`.
    final store = ref.read(recentSearchStoreProvider);
    final kept = encodeRecentSearches(recents);
    _writes = _writes.then((_) => _write(store, kept));
  }

  static Future<void> _write(RecentSearchStore store, String kept) async {
    try {
      await store.write(kept);
    } on Object catch (error, stack) {
      // Any failure, so the queue goes on to the next write. The list still holds until the app
      // closes.
      reportError(error, stack, 'while keeping the recent searches');
    }
  }
}
