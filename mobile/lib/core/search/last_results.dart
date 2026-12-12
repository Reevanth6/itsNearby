import 'dart:async';
import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../clock.dart';
import '../error_reporting.dart';
import 'results_query.dart';
import 'search_api.dart';
import 'search_page.dart';

// The last results kept for offline (OD-13, SCR-MC-05 "last results cache for that exact query";
// ST-036 design §12): the first page of the last searches, shown again when the same search finds
// no connection. In versioned secure storage, as recent searches and the location.

/// How many searches' first pages are kept (OD-13 build default).
const keptSearchesMax = 5;

/// How long a kept page may be shown (provisional, ST-036 design §7).
const keptResultsFor = Duration(hours: 24);

const _storageVersion = 1;
const _guest = 'guest';
const _user = 'user';

/// Where the kept results are on this phone.
abstract interface class LastResultsStore {
  Future<String?> read();

  Future<void> write(String kept);
}

/// The Android Keystore and the iOS Keychain, through flutter_secure_storage, like the location.
class SecureLastResultsStore implements LastResultsStore {
  const SecureLastResultsStore([this._storage = const FlutterSecureStorage()]);

  static const key = 'itsnearby.lastResults';

  final FlutterSecureStorage _storage;

  @override
  Future<String?> read() => _storage.read(key: key);

  @override
  Future<void> write(String kept) => _storage.write(key: key, value: kept);
}

final lastResultsStoreProvider = Provider<LastResultsStore>(
  (ref) => const SecureLastResultsStore(),
);

/// The one keeper of the last results, for the whole app.
final lastResultsProvider = Provider<LastResults>(
  (ref) => LastResults(ref.watch(lastResultsStoreProvider), ref.watch(clockProvider)),
);

/// A kept first page, to show offline, and when its answer came.
class KeptResults {
  const KeptResults(this.page, this.keptAt);

  final SearchPage page;
  final DateTime keptAt;
}

/// One kept search: its key, whose it is (a guest's or a signed-in user's, never which user's),
/// when it was answered and the answer as the API sent it, without its cursor.
class KeptSearch {
  const KeptSearch({
    required this.key,
    required this.isAccounts,
    required this.keptAt,
    required this.answer,
  });

  final String key;
  final bool isAccounts;
  final DateTime keptAt;
  final Map<String, dynamic> answer;

  /// Not yet [keptResultsFor] old, and not kept "after" [now] (a clock moved back).
  bool isFreshAt(DateTime now) => !keptAt.isAfter(now) && now.difference(keptAt) < keptResultsFor;

  bool isFor(SearchKey searchKey) =>
      key == keptKeyOf(searchKey) && isAccounts == (searchKey.userId != null);
}

/// The search as the API is asked it (the origin already to 3 decimals), without the page size,
/// in a fixed order: the same search always has the same key, and nothing about the user is in it.
String keptKeyOf(SearchKey searchKey) {
  final parameters = searchParametersOf(
    SearchRequest(query: searchKey.query, languageCode: searchKey.languageCode),
  )..remove('limit');
  final names = parameters.keys.toList()..sort();
  return jsonEncode({for (final name in names) name: parameters[name]});
}

/// What the store keeps: `{"version": 1, "items": [...]}`, newest first.
String encodeKeptSearches(List<KeptSearch> kept) => jsonEncode({
  'version': _storageVersion,
  'items': [
    for (final search in kept)
      {
        'key': search.key,
        'who': search.isAccounts ? _user : _guest,
        'keptAt': search.keptAt.toUtc().toIso8601String(),
        'answer': search.answer,
      },
  ],
});

/// The kept searches; none when nothing, another version or another shape is kept. An item that
/// can't be read is skipped rather than losing the others.
List<KeptSearch> decodeKeptSearches(String? kept) {
  if (kept == null) return const [];
  final Object? decoded;
  try {
    decoded = jsonDecode(kept);
  } on FormatException {
    // Its message quotes the stored text, the searches' words: never reported (S-3).
    reportError(StateError('The kept results could not be decoded'), StackTrace.current, _reading);
    return const [];
  }
  if (decoded is! Map<String, dynamic> || decoded['version'] != _storageVersion) return const [];
  final items = decoded['items'];
  if (items is! List<dynamic>) return const [];
  return [for (final item in items) ?_keptSearchIn(item)].take(keptSearchesMax).toList();
}

KeptSearch? _keptSearchIn(Object? item) {
  if (item is! Map<String, dynamic>) return null;
  final key = item['key'];
  final who = item['who'];
  final keptAt = item['keptAt'];
  final answer = item['answer'];
  if (key is! String || (who != _guest && who != _user)) return null;
  if (keptAt is! String || answer is! Map<String, dynamic>) return null;
  final time = DateTime.tryParse(keptAt);
  if (time == null) return null;
  return KeptSearch(key: key, isAccounts: who == _user, keptAt: time, answer: answer);
}

const _reading = 'while reading the kept results';

/// Keeps, finds and forgets the last results, one operation after another (CS-45): a page kept
/// just before a sign-out can't be written after the sign-out's removal, and a look-up never runs
/// before it. The store is read once; the searches are then held here (at most 5 answers). No
/// operation throws: a failure is reported and the next one goes on.
class LastResults {
  LastResults(this._store, this._clock);

  final LastResultsStore _store;
  final DateTime Function() _clock;
  List<KeptSearch>? _searches;
  Future<void> _queue = Future.value();

  /// Keeps [answer], the first page of [searchKey] as the API sent it, as the newest.
  Future<void> keep(SearchKey searchKey, Map<String, dynamic> answer) => _inTurn(() async {
    final now = _clock();
    final kept = KeptSearch(
      key: keptKeyOf(searchKey),
      isAccounts: searchKey.userId != null,
      keptAt: now,
      // Offline there is no next page to ask for. A restored list's first page asks for more
      // cards than a page holds (design §13); only a page's worth is kept.
      answer: {...answer, 'results': _firstPageOf(answer), 'nextCursor': null},
    );
    final others = (await _freshAt(now))
        .where((search) => search.key != kept.key || search.isAccounts != kept.isAccounts);
    await _save([kept, ...others].take(keptSearchesMax).toList());
  });

  /// [answer] has been read as a page, so its results are a list.
  static List<dynamic> _firstPageOf(Map<String, dynamic> answer) =>
      (answer['results'] as List<dynamic>).take(searchPageSize).toList();

  /// [searchKey]'s kept first page, read again as a fresh answer is (SRCH-05.1, LOC-05.1); none
  /// when it isn't kept, is too old, or no longer reads.
  Future<KeptResults?> keptFor(SearchKey searchKey) => _inTurn(() async {
    final kept = (await _freshAt(_clock())).where((search) => search.isFor(searchKey)).firstOrNull;
    if (kept == null) return null;
    final page = searchPageOf(kept.answer);
    return page == null || page.cards.isEmpty ? null : KeptResults(page, kept.keptAt);
  });

  /// Removes every signed-in user's kept searches: the session that kept them has ended.
  Future<void> forgetAccountResults() => _inTurn(() async {
    final searches = await _freshAt(_clock());
    if (!searches.any((search) => search.isAccounts)) return;
    await _save([
      for (final search in searches)
        if (!search.isAccounts) search,
    ]);
  });

  Future<T> _inTurn<T>(Future<T> Function() operation) {
    final result = _queue.then((_) => operation());
    _queue = result.then<void>((_) {}, onError: (Object _) {});
    return result;
  }

  /// The searches not yet too old. Ones that have become too old leave the store too (S-5).
  Future<List<KeptSearch>> _freshAt(DateTime now) async {
    final searches = _searches ?? await _read();
    final fresh = [
      for (final search in searches)
        if (search.isFreshAt(now)) search,
    ];
    if (fresh.length == searches.length) {
      _searches = searches;
    } else {
      await _save(fresh);
    }
    return fresh;
  }

  Future<List<KeptSearch>> _read() async {
    try {
      return decodeKeptSearches(await _store.read());
    } on Object catch (error, stack) {
      // An unreadable store (the Keystore key was reset, a missing plugin) starts afresh.
      reportError(error, stack, _reading);
      return const [];
    }
  }

  Future<void> _save(List<KeptSearch> searches) async {
    _searches = searches;
    try {
      await _store.write(encodeKeptSearches(searches));
    } on Object catch (error, stack) {
      // The searches still hold until the app closes.
      reportError(error, stack, 'while keeping the last results');
    }
  }
}
