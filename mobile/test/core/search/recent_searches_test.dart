import 'dart:async';
import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/search/recent_searches.dart';
import 'package:itsnearby/core/session.dart';

import '../../support/identity_api.dart';
import '../../support/location.dart';
import '../../support/recent_searches.dart';
import '../../support/test_app.dart';

// Recent searches (ENG-02, DEC-020): a guest's on this phone (ARC-07.2), an account's on the server
// (API-30.7).

const _channel = MethodChannel('plugins.it_nomads.com/flutter_secure_storage');
const _historyPath = '/v1/me/search-history';

final _now = DateTime.utc(2026, 12, 8, 10);

List<String> _texts(List<RecentSearch> recents) => [for (final recent in recents) recent.text];

/// A guest's container, its session checked and its recents read.
Future<ProviderContainer> _guest(FakeRecentSearchStore store) async {
  final container = testContainer(FakeHttpAdapter(), recentSearchStore: store, clock: () => _now);
  addTearDown(container.dispose);
  await container.read(sessionProvider.notifier).restore();
  await container.read(recentSearchesProvider.future);
  return container;
}

RecentSearchesNotifier _recents(ProviderContainer container) =>
    container.read(recentSearchesProvider.notifier);

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  group('kept on this phone as the web keeps them', () {
    test('newest first, with UTC times, under a version', () {
      final kept = encodeRecentSearches([
        RecentSearch(text: 'plumber', searchedAt: DateTime.utc(2026, 12, 8, 9)),
        RecentSearch(text: 'ನಲ್ಲಿ', searchedAt: DateTime.utc(2026, 12, 7, 9)),
      ]);

      expect(jsonDecode(kept), {
        'version': 1,
        'items': [
          {'text': 'plumber', 'searchedAt': '2026-12-08T09:00:00.000Z'},
          {'text': 'ನಲ್ಲಿ', 'searchedAt': '2026-12-07T09:00:00.000Z'},
        ],
      });
      final read = decodeRecentSearches(kept);
      expect(_texts(read), ['plumber', 'ನಲ್ಲಿ']);
      expect(read.first.searchedAt, DateTime.utc(2026, 12, 8, 9));
    });

    for (final (name, kept) in [
      ('nothing', null),
      ('text that is not JSON', 'not json'),
      ('another shape', '[]'),
      ('another version', '{"version":2,"items":[]}'),
      ('items that are not a list', '{"version":1,"items":{}}'),
    ]) {
      test('$name reads as none', () => expect(decodeRecentSearches(kept), isEmpty));
    }

    test('an item that can\'t be read is skipped rather than losing the others', () {
      final kept = jsonEncode({
        'version': 1,
        'items': [
          'plumber',
          {'text': '  ', 'searchedAt': '2026-12-08T09:00:00Z'},
          {'text': 'no time'},
          {'text': 'bad time', 'searchedAt': 'yesterday'},
          {'text': 'electrician', 'searchedAt': '2026-12-08T09:00:00Z'},
        ],
      });

      expect(_texts(decodeRecentSearches(kept)), ['electrician']);
    });

    test('at most 20 are read', () {
      final texts = [for (var index = 0; index < 25; index++) 'search $index'];

      final read = decodeRecentSearches(FakeRecentSearchStore.holding(texts).kept);

      expect(read, hasLength(maxGuestRecentSearches));
      expect(read.last.text, 'search 19');
    });

    test('in secure storage under their own key (ARC-07.2)', () async {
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
      const store = SecureRecentSearchStore();

      expect(await store.read(), isNull);
      await store.write('{"version":1}');

      expect(values, {'itsnearby.recentSearches': '{"version":1}'});
      expect(await store.read(), '{"version":1}');
    });
  });

  test("the app keeps a guest's in the secure store", () {
    final container = ProviderContainer();
    addTearDown(container.dispose);

    expect(container.read(recentSearchStoreProvider), isA<SecureRecentSearchStore>());
  });

  test('spaces collapse as the server keeps a search', () {
    expect(singleSpaced('  geyser \t repair  '), 'geyser repair');
  });

  group('a guest\'s (ENG-02, ARC-07.2)', () {
    test('are none until the stored session has been checked', () async {
      final container = testContainer(
        FakeHttpAdapter(),
        recentSearchStore: FakeRecentSearchStore.holding(['plumber']),
      );
      addTearDown(container.dispose);

      expect(await container.read(recentSearchesProvider.future), isEmpty);
    });

    test('are read from this phone', () async {
      final container = await _guest(FakeRecentSearchStore.holding(['plumber', 'electrician']));

      expect(_texts(container.read(recentSearchListProvider)), ['plumber', 'electrician']);
    });

    test('read as none while the store answers, so nothing waits for them', () async {
      final store = FakeRecentSearchStore.holding(['plumber'])..heldRead = Completer();
      final container = testContainer(FakeHttpAdapter(), recentSearchStore: store);
      addTearDown(container.dispose);
      await container.read(sessionProvider.notifier).restore();

      expect(container.read(recentSearchListProvider), isEmpty);

      store.heldRead!.complete();
      await container.read(recentSearchesProvider.future);
      expect(_texts(container.read(recentSearchListProvider)), ['plumber']);
    });

    test('that the Keystore refuses to read are reported and start afresh', () async {
      final reported = collectReportedErrors();
      final container = await _guest(FakeRecentSearchStore()..readFailure = keystoreRefused());

      expect(container.read(recentSearchListProvider), isEmpty);
      expect(reported.single.exception, isA<PlatformException>());
      expect('${reported.single.context}', 'while reading the recent searches');
    });

    test('keep a search newest first, once whatever its case, spaces collapsed', () async {
      final store = FakeRecentSearchStore.holding(['electrician', 'Plumber near me']);
      final container = await _guest(store);

      await _recents(container).rememberGuestSearch('  plumber   NEAR me ');
      await pumpEventQueue();

      expect(store.texts, ['plumber NEAR me', 'electrician']);
      expect(_texts(container.read(recentSearchListProvider)), store.texts);
      expect(decodeRecentSearches(store.kept).first.searchedAt, _now);
    });

    test('keep at most 20, dropping the oldest', () async {
      final store = FakeRecentSearchStore.holding([
        for (var index = 0; index < 20; index++) 'search $index',
      ]);
      final container = await _guest(store);

      await _recents(container).rememberGuestSearch('newest');
      await pumpEventQueue();

      expect(store.texts, hasLength(maxGuestRecentSearches));
      expect(store.texts.first, 'newest');
      expect(store.texts.last, 'search 18');
    });

    test('keep nothing for a blank search', () async {
      final store = FakeRecentSearchStore.holding(['plumber']);
      final container = await _guest(store);

      await _recents(container).rememberGuestSearch('   ');

      expect(store.writes, isEmpty);
    });

    test('kept before the store has been read are not lost when it is', () async {
      final store = FakeRecentSearchStore.holding(['plumber'])..heldRead = Completer();
      final container = testContainer(FakeHttpAdapter(), recentSearchStore: store);
      addTearDown(container.dispose);
      await container.read(sessionProvider.notifier).restore();
      final remembering = _recents(container).rememberGuestSearch('electrician');

      store.heldRead!.complete();
      await remembering;
      await pumpEventQueue();

      expect(store.texts, ['electrician', 'plumber']);
    });

    test(
      'that the Keystore refuses to keep are reported, and still show until the app closes',
      () async {
        final reported = collectReportedErrors();
        final store = FakeRecentSearchStore()..writeFailure = keystoreRefused();
        final container = await _guest(store);

        await _recents(container).rememberGuestSearch('plumber');
        await pumpEventQueue();

        expect(_texts(container.read(recentSearchListProvider)), ['plumber']);
        expect('${reported.single.context}', 'while keeping the recent searches');
      },
    );

    test('lose the one removed, on this phone', () async {
      final store = FakeRecentSearchStore.holding(['plumber', 'electrician']);
      final container = await _guest(store);

      await _recents(container).remove(container.read(recentSearchListProvider).first);
      await pumpEventQueue();

      expect(_texts(container.read(recentSearchListProvider)), ['electrician']);
      expect(store.texts, ['electrician']);
    });

    test('are cleared from this phone', () async {
      final store = FakeRecentSearchStore.holding(['plumber']);
      final container = await _guest(store);

      await _recents(container).clear();
      await pumpEventQueue();

      expect(container.read(recentSearchListProvider), isEmpty);
      expect(jsonDecode(store.kept!), {'version': 1, 'items': <Object>[]});
    });
  });

  group('a signed-in user\'s (API-30.7)', () {
    late FakeIdentityApi api;
    late FakeRecentSearchStore store;
    late ProviderContainer container;

    setUp(() async {
      api = FakeIdentityApi(() => _now);
      api.answers[_historyPath] = (request) => request.method == 'DELETE'
          ? const FakeResponse(204)
          : {
              'items': [
                {'id': 'h-1', 'queryText': 'plumber near me', 'searchedAt': '2026-12-08T09:00:00Z'},
                {'id': 'h-2', 'queryText': 'ನಲ್ಲಿ ರಿಪೇರಿ', 'searchedAt': '2026-12-07T09:00:00Z'},
              ],
            };
      // A guest's searches left on this phone: not the account's (merging them is ST-072).
      store = FakeRecentSearchStore.holding(['electrician']);
      container = testContainer(
        api.adapter,
        store: FakeSessionStore(refreshToken: 'refresh-0'),
        recentSearchStore: store,
        clock: () => _now,
      );
      addTearDown(container.dispose);
      await container.read(sessionProvider.notifier).restore();
    });

    test('are the account\'s, read with their token', () async {
      final recents = await container.read(recentSearchesProvider.future);

      expect(_texts(recents), ['plumber near me', 'ನಲ್ಲಿ ರಿಪೇರಿ']);
      expect(recents.first.searchedAt, DateTime.utc(2026, 12, 8, 9));
      final request = api.requestsTo(_historyPath).single;
      expect(request.method, 'GET');
      expect(request.headers['Authorization'], 'Bearer access-for-refresh-1');
    });

    test('that can\'t be loaded show as none: recents are never an error (SCR-MC-04)', () async {
      api.answers[_historyPath] = (_) => problem(503, 'unavailable');

      expect(await container.read(recentSearchesProvider.future), isEmpty);
    });

    test('in an answer the app can\'t read show as none, and are reported (CS-17)', () async {
      final reported = collectReportedErrors();
      api.answers[_historyPath] = (_) => {
        'items': [
          {'text': 'plumber'},
        ],
      };

      expect(await container.read(recentSearchesProvider.future), isEmpty);
      expect('${reported.single.context}', 'while reading $_historyPath');
    });

    test('are recorded by the server when they search, so nothing is kept on this phone', () async {
      await container.read(recentSearchesProvider.future);

      await _recents(container).rememberGuestSearch('geyser repair');

      expect(store.writes, isEmpty);
      expect(_texts(container.read(recentSearchListProvider)), ['plumber near me', 'ನಲ್ಲಿ ರಿಪೇರಿ']);
    });

    test('lose the one removed, on the server', () async {
      final recents = await container.read(recentSearchesProvider.future);
      api.answers['$_historyPath/h-1'] = (_) => const FakeResponse(204);

      await _recents(container).remove(recents.first);

      final request = api.requestsTo('$_historyPath/h-1').single;
      expect(request.method, 'DELETE');
      expect(request.headers['Authorization'], 'Bearer access-for-refresh-1');
      expect(_texts(container.read(recentSearchListProvider)), ['ನಲ್ಲಿ ರಿಪೇರಿ']);
      expect(store.writes, isEmpty);
    });

    test('lose one that another device removed first', () async {
      final recents = await container.read(recentSearchesProvider.future);
      api.answers['$_historyPath/h-1'] = (_) => problem(404, 'not_found');

      await _recents(container).remove(recents.first);

      expect(_texts(container.read(recentSearchListProvider)), ['ನಲ್ಲಿ ರಿಪೇರಿ']);
    });

    test('keep one the server fails to remove, and the caller hears why', () async {
      final recents = await container.read(recentSearchesProvider.future);
      api.answers['$_historyPath/h-1'] = (_) => problem(503, 'unavailable');

      await expectLater(_recents(container).remove(recents.first), throwsA(isA<ApiProblem>()));

      expect(container.read(recentSearchListProvider), hasLength(2));
    });

    test('removed at the same moment both go, whichever answer comes first', () async {
      final recents = await container.read(recentSearchesProvider.future);
      final held = Completer<Object?>();
      api.answers['$_historyPath/h-1'] = (_) => held.future;
      api.answers['$_historyPath/h-2'] = (_) => const FakeResponse(204);

      final first = _recents(container).remove(recents.first);
      await _recents(container).remove(recents.last);
      held.complete(const FakeResponse(204));
      await first;

      expect(container.read(recentSearchListProvider), isEmpty);
    });

    test('are cleared on the server', () async {
      await container.read(recentSearchesProvider.future);

      await _recents(container).clear();

      final request = api.requestsTo(_historyPath).last;
      expect(request.method, 'DELETE');
      expect(request.headers['Authorization'], 'Bearer access-for-refresh-1');
      expect(container.read(recentSearchListProvider), isEmpty);
      expect(store.writes, isEmpty);
    });

    test('that the server fails to clear stay, and the caller hears why', () async {
      await container.read(recentSearchesProvider.future);
      api.answers[_historyPath] = (_) => problem(503, 'unavailable');

      await expectLater(_recents(container).clear(), throwsA(isA<ApiProblem>()));

      expect(container.read(recentSearchListProvider), hasLength(2));
    });

    test('are not read again when the token is refreshed (CS-42)', () async {
      // A token that is stale at once: every request refreshes it first, setting the session again.
      api.accessLifetime = Duration.zero;
      final refreshing = testContainer(
        api.adapter,
        store: FakeSessionStore(refreshToken: 'refresh-0'),
        recentSearchStore: store,
        clock: () => _now,
      );
      addTearDown(refreshing.dispose);
      await refreshing.read(sessionProvider.notifier).restore();

      final recents = await refreshing.read(recentSearchesProvider.future);
      await pumpEventQueue();

      expect(_texts(recents), ['plumber near me', 'ನಲ್ಲಿ ರಿಪೇರಿ']);
      expect(
        api.requestsTo(_historyPath).single.headers['Authorization'],
        // Rotated at start, by the start's consents check (design ST-043 §2.1), and for the read.
        'Bearer access-for-refresh-4',
      );
      expect(refreshing.read(recentSearchesProvider).value, same(recents));
    });

    test('become a guest\'s again on signing out', () async {
      await container.read(recentSearchesProvider.future);

      await container.read(sessionProvider.notifier).signOut();

      expect(_texts(await container.read(recentSearchesProvider.future)), ['electrician']);
    });
  });
}
