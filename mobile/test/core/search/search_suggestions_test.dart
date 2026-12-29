import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/recent_searches.dart';
import 'package:itsnearby/core/search/search_suggestions.dart';
import 'package:itsnearby/core/session.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';

// API-20.2 suggestions as the user types (SRCH-01.2, SRCH-02.1, DEC-020).

const _path = '/v1/search/suggestions';

Map<String, Object?> _suggestion(String text, String kind, {String locale = 'en'}) => {
  'text': text,
  'kind': kind,
  'id': kind == 'RECENT' ? null : 'id-$text',
  'locale': locale,
};

Suggestion _parsed(String text, SuggestionKind kind) =>
    Suggestion(text: text, kind: kind, languageCode: 'en', id: 'id-$text');

RecentSearch _recent(String text) =>
    RecentSearch(text: text, searchedAt: DateTime.utc(2026, 12, 7, 9));

List<String> _texts(Iterable<Suggestion> suggestions) => [
  for (final suggestion in suggestions) suggestion.text,
];

/// The answer for [query], kept alive while the test reads it.
Future<Suggestions> _suggestionsFor(ProviderContainer container, SuggestionQuery query) {
  final subscription = container.listen(suggestionsProvider(query).future, (_, _) {});
  addTearDown(subscription.close);
  return subscription.read();
}

void main() {
  group('when to ask (SRCH-01.2)', () {
    test('from 2 characters, not counting the spaces around them', () {
      expect(isLongEnoughToSuggest(''), isFalse);
      expect(isLongEnoughToSuggest('  p  '), isFalse);
      expect(isLongEnoughToSuggest(' pl '), isTrue);
    });

    test('or from 1 Kannada letter, however many code points it is made of', () {
      expect(isLongEnoughToSuggest('ನ'), isTrue);
      expect(isLongEnoughToSuggest('ಕೊ'), isTrue);
    });

    test('counting what a reader sees as one character as one', () {
      // One emoji with its skin tone: 4 UTF-16 units, 1 character.
      expect(isLongEnoughToSuggest('👍🏽'), isFalse);
    });
  });

  test('text in Kannada script is marked kn, so it shows in a Kannada font (NFR-11)', () {
    expect(languageCodeOfText('ನಲ್ಲಿ repair'), 'kn');
    expect(languageCodeOfText('nalli repair'), 'en');
  });

  group('a guest\'s recent searches on this phone (ENG-02, DEC-020)', () {
    test('match from the start or at a later word, whatever the case and spaces', () {
      final recents = [
        _recent('Plumber  near me'),
        _recent('tap plumber'),
        _recent('applumber'),
        _recent('electrician'),
      ];

      final matching = matchingRecentSearches('  PLUMB ', recents);

      expect(_texts(matching), ['Plumber  near me', 'tap plumber']);
      expect(matching.first.kind, SuggestionKind.recent);
      expect(matching.first.id, isNull);
    });

    test('are at most 3, newest first, each marked with its script', () {
      final recents = [
        _recent('ನಲ್ಲಿ ರಿಪೇರಿ'),
        _recent('a b'),
        _recent('a c'),
        _recent('a d'),
        _recent('a e'),
      ];

      final matching = matchingRecentSearches('a', recents);

      expect(_texts(matching), ['a b', 'a c', 'a d']);
      expect(matchingRecentSearches('ನಲ್ಲಿ', recents).single.languageCode, 'kn');
    });
  });

  group('the list', () {
    test('has the recents first, then the answer\'s, once per text whatever its case', () {
      final answer = Suggestions(
        suggestions: [
          _parsed('Plumber near me', SuggestionKind.recent),
          _parsed('Plumbing', SuggestionKind.category),
        ],
        didYouMean: _parsed('plumber', SuggestionKind.category),
        place: _parsed('Whitefield', SuggestionKind.locality),
      );

      final merged = withRecentSearches(answer, [Suggestion.recent('plumber  NEAR me')]);

      expect(_texts(merged.suggestions), ['plumber  NEAR me', 'Plumbing']);
      expect(merged.didYouMean?.text, 'plumber');
      expect(merged.place?.text, 'Whitefield');
    });

    test('has at most 8 (SRCH-01.2)', () {
      final answer = Suggestions(
        suggestions: [
          for (var index = 0; index < 8; index++)
            _parsed('category $index', SuggestionKind.category),
        ],
      );

      final merged = withRecentSearches(answer, [Suggestion.recent('recent')]);

      expect(merged.suggestions, hasLength(maxSuggestions));
      expect(merged.suggestions.first.text, 'recent');
      expect(merged.suggestions.last.text, 'category 6');
    });

    test('reads in its groups\' order: recent, category, brand, locality (DEC-020)', () {
      final answer = Suggestions(
        suggestions: [
          _parsed('Jayanagar', SuggestionKind.locality),
          _parsed('Bosch', SuggestionKind.brand),
          _parsed('Plumbing', SuggestionKind.category),
          _parsed('plumber near me', SuggestionKind.recent),
          _parsed('Painting', SuggestionKind.category),
        ],
        didYouMean: _parsed('plumber', SuggestionKind.category),
        place: _parsed('Whitefield', SuggestionKind.locality),
      );

      final ordered = answer.inGroupOrder();

      expect(_texts(ordered.suggestions), [
        'plumber near me',
        'Plumbing',
        'Painting',
        'Bosch',
        'Jayanagar',
      ]);
      expect(ordered.didYouMean?.text, 'plumber');
      expect(ordered.place?.text, 'Whitefield');
    });
  });

  group('GET $_path (API-20.2)', () {
    late FakeHttpAdapter adapter;
    late ProviderContainer container;

    setUp(() {
      adapter = FakeHttpAdapter(
        body: {
          'suggestions': [
            _suggestion('Plumbing', 'CATEGORY'),
            _suggestion('ನಲ್ಲಿ ರಿಪೇರಿ', 'CATEGORY', locale: 'kn'),
            _suggestion('Jayanagar', 'LOCALITY'),
          ],
          'didYouMean': null,
        },
      );
      container = testContainer(adapter);
      addTearDown(container.dispose);
    });

    test('asks with the text trimmed and the app language, without a token for a guest', () async {
      final answer = await _suggestionsFor(container, (text: '  nalli ', languageCode: 'kn'));

      final request = adapter.requests.single;
      expect(request.path, _path);
      expect(request.queryParameters, {'q': 'nalli', 'lang': 'kn'});
      expect(request.headers.containsKey('Authorization'), isFalse);
      expect(_texts(answer.suggestions), ['Plumbing', 'ನಲ್ಲಿ ರಿಪೇರಿ', 'Jayanagar']);
      expect(answer.suggestions[1].languageCode, 'kn');
      expect(answer.suggestions[2].kind, SuggestionKind.locality);
      expect(answer.suggestions[2].id, 'id-Jayanagar');
      expect(answer.didYouMean, isNull);
    });

    test('reads the spelling to suggest when nothing completes the text (SRCH-01.2)', () async {
      adapter.body = {'suggestions': <Object>[], 'didYouMean': _suggestion('plumber', 'CATEGORY')};

      final answer = await _suggestionsFor(container, (text: 'plumbr', languageCode: 'en'));

      expect(answer.suggestions, isEmpty);
      expect(answer.didYouMean?.text, 'plumber');
    });

    test(
      'a signed-in user\'s request carries their token, so the answer has their recents',
      () async {
        final now = DateTime.utc(2026, 12, 8, 10);
        final api = FakeIdentityApi(() => now);
        api.answers[_path] = (_) => {
          'suggestions': [_suggestion('plumber near me', 'RECENT')],
          'didYouMean': null,
        };
        final signedIn = testContainer(
          api.adapter,
          store: FakeSessionStore(refreshToken: 'refresh-0'),
          clock: () => now,
        );
        addTearDown(signedIn.dispose);
        await signedIn.read(sessionProvider.notifier).restore();

        final answer = await _suggestionsFor(signedIn, (text: 'pl', languageCode: 'en'));

        expect(
          api.requestsTo(_path).single.headers['Authorization'],
          'Bearer access-for-refresh-1',
        );
        expect(answer.suggestions.single.kind, SuggestionKind.recent);
        expect(answer.suggestions.single.id, isNull);
      },
    );

    test('a token refresh doesn\'t ask again (CS-42)', () async {
      final now = DateTime.utc(2026, 12, 8, 10);
      // A token that is stale at once: every request refreshes it first, setting the session again.
      final api = FakeIdentityApi(() => now)..accessLifetime = Duration.zero;
      final signedIn = testContainer(
        api.adapter,
        store: FakeSessionStore(refreshToken: 'refresh-0'),
        clock: () => now,
      );
      addTearDown(signedIn.dispose);
      await signedIn.read(sessionProvider.notifier).restore();

      await _suggestionsFor(signedIn, (text: 'pl', languageCode: 'en'));
      await pumpEventQueue();

      // Rotated at start, by the start's consents check (design ST-043 §2.1), and for the ask.
      expect(api.requestsTo(_path).single.headers['Authorization'], 'Bearer access-for-refresh-3');
    });

    test("another user signed in asks again, as the answer holds the user's recents", () async {
      var now = DateTime.utc(2026, 12, 8, 10);
      final api = FakeIdentityApi(() => now);
      final signedIn = testContainer(
        api.adapter,
        store: FakeSessionStore(refreshToken: 'refresh-0'),
        clock: () => now,
      );
      addTearDown(signedIn.dispose);
      await signedIn.read(sessionProvider.notifier).restore();
      await _suggestionsFor(signedIn, (text: 'pl', languageCode: 'en'));

      // The session moves to another account without passing through a guest's.
      api.userId = 'user-2';
      now = now.add(api.accessLifetime);
      await signedIn.read(sessionProvider.notifier).accessToken();
      await pumpEventQueue();

      expect(
        [for (final ask in api.requestsTo(_path)) ask.headers['Authorization']],
        ['Bearer access-for-refresh-1', 'Bearer access-for-refresh-2'],
      );
    });

    test('a failure answers none, silently and once: search still works (SCR-MC-04)', () async {
      adapter.respond = (_) => problem(503, 'unavailable');
      final reported = collectReportedErrors();

      final answer = await _suggestionsFor(container, (text: 'pl', languageCode: 'en'));

      expect(answer.suggestions, isEmpty);
      expect(answer.didYouMean, isNull);
      expect(adapter.requests, hasLength(1));
      expect(reported, isEmpty);
    });

    test('a web page in the way answers none, unreported: there is no field to name', () async {
      adapter.respond = (_) => const FakeResponse.page(200, '<html>Captive portal</html>');
      final reported = collectReportedErrors();

      final answer = await _suggestionsFor(container, (text: 'pl', languageCode: 'en'));

      expect(answer.suggestions, isEmpty);
      expect(reported, isEmpty);
    });

    for (final (name, body) in [
      ('a missing list', <String, Object?>{'didYouMean': null}),
      (
        'an unknown kind',
        {
          'suggestions': [_suggestion('Plumbing', 'SHOP')],
          'didYouMean': null,
        },
      ),
      (
        'an unknown locale',
        {
          'suggestions': [_suggestion('Plumbing', 'CATEGORY', locale: 'hi')],
          'didYouMean': null,
        },
      ),
      (
        'an empty text',
        {
          'suggestions': [_suggestion('', 'CATEGORY')],
          'didYouMean': null,
        },
      ),
    ]) {
      test(
        'an answer with $name answers none, and is reported so a changed API shows (CS-17)',
        () async {
          adapter.body = body;
          final reported = collectReportedErrors();

          final answer = await _suggestionsFor(container, (text: 'pl', languageCode: 'en'));

          expect(answer.suggestions, isEmpty);
          expect('${reported.single.context}', 'while reading the search suggestions');
        },
      );
    }

    test('a text typed past has its request cancelled (CS-42)', () async {
      final held = Completer<Object?>();
      adapter.respond = (_) => held.future;
      final subscription = container.listen(
        suggestionsProvider((text: 'pl', languageCode: 'en')),
        (_, _) {},
      );
      await pumpEventQueue();

      subscription.close();
      await container.pump();

      expect(adapter.requests.single.cancelToken?.isCancelled, isTrue);
      held.complete(const {'suggestions': <Object>[], 'didYouMean': null});
    });
  });
}
