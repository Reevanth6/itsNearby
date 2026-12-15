import 'dart:async';
import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/search/last_results.dart';
import 'package:itsnearby/core/search/results_query.dart';
import 'package:itsnearby/core/search/search_api.dart';

import '../../features/results/results_test_app.dart';
import '../../support/last_results.dart';
import '../../support/test_app.dart';

// The last results kept for offline (OD-13, SCR-MC-05; ST-036 design §12, security review S-3 to
// S-5): the first page of the last 5 searches, for 24 hours, a guest's apart from a user's.

const _channel = MethodChannel('plugins.it_nomads.com/flutter_secure_storage');
const _koramangala = GeoPoint(12.935, 77.624);
const _bulb = SearchKey(
  query: ResultsQuery(text: 'bulb', radiusKm: 5, origin: _koramangala),
  languageCode: 'en',
  userId: null,
);

SearchKey _search(String text, {String? userId, String languageCode = 'en'}) => SearchKey(
  query: ResultsQuery(text: text, radiusKm: 5, origin: _koramangala),
  languageCode: languageCode,
  userId: userId,
);

/// API-20.1's first page with [titles]' cards, and a next page to ask for.
Map<String, dynamic> _answer(List<int> numbers) => jsonDecode(
  jsonEncode(resultsPage([for (final number in numbers) resultCard(number)], next: 'c2')),
) as Map<String, dynamic>;

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  late DateTime now;
  late FakeLastResultsStore store;
  late LastResults lastResults;

  setUp(() {
    now = DateTime.utc(2026, 12, 12, 10);
    store = FakeLastResultsStore();
    lastResults = LastResults(store, () => now);
  });

  List<String> titlesOf(KeptResults? kept) => [for (final card in kept!.page.cards) card.title];

  group('what is kept', () {
    test('a first page, with its key, whose it is and when, without its cursor', () async {
      await lastResults.keep(_bulb, _answer([1, 2]));

      final kept = store.searches.single;
      expect(kept.key, keptKeyOf(_bulb));
      expect(kept.isAccounts, isFalse);
      expect(kept.keptAt, now);
      expect(kept.answer['nextCursor'], isNull);
      expect(store.kept, contains('"keptAt":"2026-12-12T10:00:00.000Z"'));
      expect(store.kept, contains('"who":"guest"'));
      expect(store.kept, startsWith('{"version":1,'));
    });

    test(
      "a restored list's longer first page keeps a page's worth of cards (design §13)",
      () async {
        await lastResults.keep(
          _bulb,
          _answer([for (var number = 1; number <= 50; number++) number]),
        );

        final kept = await lastResults.keptFor(_bulb);

        expect(titlesOf(kept), [
          for (var number = 1; number <= searchPageSize; number++) 'Bulb $number',
        ]);
      },
    );

    test('an answer without a list of results is not kept', () async {
      await lastResults.keep(_bulb, _answer([1])..remove('results'));

      expect(store.writes, isEmpty);
      expect(await lastResults.keptFor(_bulb), isNull);
    });

    test('the key is the search as the API is asked it: rounded, sorted, without the page size '
        "or anyone's id", () {
      const query = ResultsQuery(text: 'bulb', radiusKm: 5, origin: GeoPoint(12.93456, 77.62449));
      const signedIn = SearchKey(query: query, languageCode: 'kn', userId: 'user-1');

      expect(
        keptKeyOf(signedIn),
        '{"lang":"kn","lat":"12.935","lon":"77.624","q":"bulb","radiusKm":"5"}',
      );
      expect(keptKeyOf(_bulb), keptKeyOf(_search('bulb')));
      expect(keptKeyOf(_bulb), isNot(keptKeyOf(_search('bulb', languageCode: 'kn'))));
      expect(keptKeyOf(_bulb), isNot(keptKeyOf(_search('bulbs'))));
    });

    test('the same search again replaces its entry and comes first; a sixth pushes out the '
        'oldest', () async {
      for (final text in ['a', 'b', 'c', 'd', 'e']) {
        await lastResults.keep(_search(text), _answer([1]));
      }
      await lastResults.keep(_search('c'), _answer([2]));
      await lastResults.keep(_search('f'), _answer([3]));

      expect(
        [for (final kept in store.searches) kept.key],
        [
          for (final text in ['f', 'c', 'e', 'd', 'b']) keptKeyOf(_search(text)),
        ],
      );
      expect(titlesOf(await lastResults.keptFor(_search('c'))), ['Bulb 2']);
      expect(await lastResults.keptFor(_search('a')), isNull);
    });

    test("a guest's and a signed-in user's same search are kept apart", () async {
      await lastResults.keep(_bulb, _answer([1]));
      await lastResults.keep(_search('bulb', userId: 'user-1'), _answer([2]));

      expect(store.searches, hasLength(2));
      expect(titlesOf(await lastResults.keptFor(_bulb)), ['Bulb 1']);
      expect(titlesOf(await lastResults.keptFor(_search('bulb', userId: 'user-9'))), ['Bulb 2']);
      expect(await lastResults.keptFor(_search('bulbs')), isNull);
    });
  });

  group('when it is shown', () {
    test('for 24 hours, then never, and it leaves the store (S-5)', () async {
      await lastResults.keep(_bulb, _answer([1]));

      now = now.add(keptResultsFor - const Duration(seconds: 1));
      expect(titlesOf(await lastResults.keptFor(_bulb)), ['Bulb 1']);
      now = now.add(const Duration(seconds: 1));
      expect(await lastResults.keptFor(_bulb), isNull);

      expect(store.searches, isEmpty);
    });

    test('an entry read from the store already expired leaves it at the first look-up', () async {
      await lastResults.keep(_bulb, _answer([1]));
      now = now.add(const Duration(days: 3));
      final afterRestart = LastResults(store, () => now);

      expect(await afterRestart.keptFor(_search('other')), isNull);

      expect(store.searches, isEmpty);
    });

    test('never when kept "after" now, as when the clock was moved back', () async {
      await lastResults.keep(_bulb, _answer([1]));
      now = now.subtract(const Duration(minutes: 1));

      expect(await lastResults.keptFor(_bulb), isNull);
    });

    test(
      'read again as a fresh answer: a potential seller keeps no offer details (SRCH-05.1)',
      () async {
        final reported = collectReportedErrors();
        final answer = _answer([1]);
        answer['results'] = [
          resultCard(
            1,
            kind: 'POTENTIAL_SELLER',
            changes: {
              'disclaimer': 'Product availability not confirmed',
              'managementStatus': 'NEVER_MANAGED',
              'price': {
                'type': 'FIXED',
                'amount': 120,
                'confirmedAt': '2026-12-11T10:00:00Z',
                'freshness': 'FRESH',
              },
            },
          ),
        ];
        await lastResults.keep(_bulb, answer);

        final kept = await lastResults.keptFor(_bulb);

        expect(kept!.page.cards.single.price, isNull);
        expect(reported, isNotEmpty);
      },
    );

    test('an answer that no longer reads is not shown', () async {
      collectReportedErrors();
      await lastResults.keep(_bulb, _answer([1]));
      final search = store.searches.single;
      store.kept = encodeKeptSearches([
        KeptSearch(
          key: search.key,
          isAccounts: search.isAccounts,
          keptAt: search.keptAt,
          answer: search.answer..remove('results'),
        ),
      ]);
      // Read again, as when the app next starts after an update.
      lastResults = LastResults(store, () => now);

      expect(await lastResults.keptFor(_bulb), isNull);
    });

    test('a page whose every card no longer reads is not shown', () async {
      collectReportedErrors();
      final answer = _answer([1]);
      answer['results'] = [
        <String, Object?>{'resultKind': 'EXACT_OFFER'},
      ];
      await lastResults.keep(_bulb, answer);

      expect(await lastResults.keptFor(_bulb), isNull);
    });
  });

  group('forgetting a signed-in session (S-4)', () {
    test("removes every signed-in user's searches and keeps a guest's", () async {
      await lastResults.keep(_bulb, _answer([1]));
      await lastResults.keep(_search('fan', userId: 'user-1'), _answer([2]));

      await lastResults.forgetAccountResults();

      expect([for (final kept in store.searches) kept.isAccounts], [false]);
      expect(await lastResults.keptFor(_search('fan', userId: 'user-2')), isNull);
    });

    test('writes nothing when there are none', () async {
      await lastResults.keep(_bulb, _answer([1]));

      await lastResults.forgetAccountResults();

      expect(store.writes, hasLength(1));
    });

    test(
      'a page kept just before it is gone after it, and a look-up after it finds none',
      () async {
        store.heldWrite = Completer();
        final keeping = lastResults.keep(_search('fan', userId: 'user-1'), _answer([2]));
        final forgetting = lastResults.forgetAccountResults();
        final lookingUp = lastResults.keptFor(_search('fan', userId: 'user-2'));

        store.heldWrite!.complete();
        await Future.wait([keeping, forgetting]);

        expect(await lookingUp, isNull);
        expect(store.searches, isEmpty);
      },
    );
  });

  group('what the store holds', () {
    test('nothing, another version or another shape is no search', () {
      expect(decodeKeptSearches(null), isEmpty);
      expect(decodeKeptSearches('{"version":2,"items":[]}'), isEmpty);
      expect(decodeKeptSearches('[]'), isEmpty);
      expect(decodeKeptSearches('{"version":1,"items":{}}'), isEmpty);
    });

    test("text that can't be decoded is reported without its words (S-3)", () {
      final reported = collectReportedErrors();

      expect(decodeKeptSearches('{"version":1,"items":[{"key":"geyser repair'), isEmpty);

      expect(reported.single.exception, isA<StateError>());
      expect(reported.single.toString(), isNot(contains('geyser')));
    });

    test("an item that can't be read is skipped, the others kept", () {
      final good = {
        'key': 'k',
        'who': 'user',
        'keptAt': '2026-12-12T10:00:00Z',
        'answer': <String, Object?>{},
      };
      final items = [
        'not an item',
        {...good, 'key': 1},
        {...good, 'who': 'someone'},
        {...good, 'who': 7},
        {...good, 'keptAt': 7},
        {...good, 'keptAt': 'yesterday'},
        {...good, 'answer': <Object>[]},
        good,
      ];

      final read = decodeKeptSearches(jsonEncode({'version': 1, 'items': items}));

      expect(read.single.isAccounts, isTrue);
      expect(read.single.keptAt, DateTime.utc(2026, 12, 12, 10));
    });

    test('at most 5 are read', () {
      final item = {'key': 'k', 'who': 'guest', 'keptAt': '2026-12-12T10:00:00Z', 'answer': {}};

      final read = decodeKeptSearches(
        jsonEncode({
          'version': 1,
          'items': [for (var index = 0; index < 7; index++) item],
        }),
      );

      expect(read, hasLength(keptSearchesMax));
    });

    test("a store that can't be read starts afresh, reported", () async {
      final reported = collectReportedErrors();
      store.readFailure = PlatformException(code: 'keystore');

      expect(await lastResults.keptFor(_bulb), isNull);
      await lastResults.keep(_bulb, _answer([1]));

      expect(reported.single.exception, isA<PlatformException>());
      expect(store.searches, hasLength(1));
    });

    test("a write that fails is reported; the page still shows until the app closes", () async {
      final reported = collectReportedErrors();
      store.writeFailure = PlatformException(code: 'keystore');

      await lastResults.keep(_bulb, _answer([1]));

      expect(reported.single.exception, isA<PlatformException>());
      expect(titlesOf(await lastResults.keptFor(_bulb)), ['Bulb 1']);
    });

    test('in secure storage under its own key', () async {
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
      const secure = SecureLastResultsStore();

      expect(await secure.read(), isNull);
      await secure.write('{"version":1}');

      expect(values, {'itsnearby.lastResults': '{"version":1}'});
    });

    test('the app keeps them in the secure store, through one keeper', () {
      final container = ProviderContainer();
      addTearDown(container.dispose);

      expect(container.read(lastResultsStoreProvider), isA<SecureLastResultsStore>());
      expect(container.read(lastResultsProvider), same(container.read(lastResultsProvider)));
    });
  });
}
