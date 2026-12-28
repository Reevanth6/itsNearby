import 'package:dio/dio.dart';
import 'package:flutter/widgets.dart' show StringCharacters;
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_client.dart';
import '../error_reporting.dart';
import '../session.dart';
import 'recent_searches.dart';

// API-20.2 suggestions as the user types (SRCH-01.2, SRCH-02.1, DEC-020): categories, brands,
// localities and, when signed in, the user's recent searches; "Did you mean" when nothing
// completes.

/// API-20.1 refuses a longer search text (`Search:MaxQueryLength`, counted in UTF-16 code units).
const maxSearchQueryLength = 200;

/// How long typing must pause before the screen asks (as the web and the locality search).
const suggestionDelay = Duration(milliseconds: 250);

/// SRCH-01.2: at most 8 suggestions, at most 3 of them recent searches (as the API's defaults).
const maxSuggestions = 8;
const maxRecentSuggestions = 3;

/// A stalled answer must not leave the screen waiting: past this it shows no suggestions.
const _suggestionTimeout = Duration(seconds: 5);

/// SRCH-01.2: 2 characters, or 1 Kannada grapheme cluster, before the API suggests anything.
const _minCharacters = 2;
final _kannada = RegExp('[ಀ-೿]');

/// What a suggestion is (API-20.2 `kind`), in the order the search screen groups them (DEC-020).
enum SuggestionKind {
  recent('RECENT'),
  category('CATEGORY'),
  brand('BRAND'),
  locality('LOCALITY');

  const SuggestionKind(this.apiName);

  final String apiName;

  static SuggestionKind fromApi(Object? apiName) {
    for (final kind in values) {
      if (kind.apiName == apiName) return kind;
    }
    throw FormatException('Unknown suggestion kind $apiName');
  }
}

/// One suggestion: [languageCode] is kn when its text is in Kannada script, so it is shown in a
/// Kannada font. Recent searches kept on this phone have no [id].
class Suggestion {
  const Suggestion({required this.text, required this.kind, required this.languageCode, this.id});

  factory Suggestion.recent(String text) =>
      Suggestion(text: text, kind: SuggestionKind.recent, languageCode: languageCodeOfText(text));

  /// API-20.2's SuggestionDto; a [FormatException] or [TypeError] for anything else (CS-17).
  factory Suggestion.fromJson(Map<String, dynamic> json) {
    final text = json['text'] as String;
    final languageCode = json['locale'] as String;
    if (text.isEmpty) throw const FormatException('A suggestion without text');
    if (!_languageCodes.contains(languageCode)) {
      throw FormatException('Unknown suggestion locale $languageCode');
    }
    return Suggestion(
      text: text,
      kind: SuggestionKind.fromApi(json['kind']),
      languageCode: languageCode,
      id: json['id'] as String?,
    );
  }

  static const _languageCodes = {'en', 'kn'};

  final String text;
  final SuggestionKind kind;
  final String languageCode;
  final String? id;
}

class Suggestions {
  const Suggestions({required this.suggestions, this.didYouMean, this.place});

  factory Suggestions.fromJson(Map<String, dynamic> json) {
    final didYouMean = json['didYouMean'] as Map<String, dynamic>?;
    final place = json['place'] as Map<String, dynamic>?;
    return Suggestions(
      suggestions: [
        for (final suggestion in json['suggestions'] as List<dynamic>)
          Suggestion.fromJson(suggestion as Map<String, dynamic>),
      ],
      didYouMean: didYouMean == null ? null : Suggestion.fromJson(didYouMean),
      place: place == null ? null : Suggestion.fromJson(place),
    );
  }

  static const none = Suggestions(suggestions: []);

  final List<Suggestion> suggestions;

  /// The spelling the API would search instead, when nothing completes the text (SRCH-01.2).
  final Suggestion? didYouMean;

  /// The locality the text names, which its search would start from (SRCH-03.1).
  final Suggestion? place;

  /// The suggestions in their groups' order (recent, category, brand, locality), so the list reads
  /// top to bottom in the order the groups show.
  Suggestions inGroupOrder() => Suggestions(
    suggestions: [
      for (final kind in SuggestionKind.values)
        ...suggestions.where((suggestion) => suggestion.kind == kind),
    ],
    didYouMean: didYouMean,
    place: place,
  );
}

/// Whether [text] is long enough to ask for suggestions (the API answers nothing shorter).
bool isLongEnoughToSuggest(String text) {
  final trimmed = text.trim();
  return _kannada.hasMatch(trimmed) || trimmed.characters.length >= _minCharacters;
}

/// kn when [text] has Kannada script, so it shows in a Kannada font (as the API marks suggestions).
String languageCodeOfText(String text) => _kannada.hasMatch(text) ? 'kn' : 'en';

/// A guest's recent searches on this phone that start with [typed], or have a later word that
/// does, as the API matches an account's (ENG-02, DEC-020): newest first, at most 3.
List<Suggestion> matchingRecentSearches(String typed, List<RecentSearch> recents) {
  final wanted = _comparable(typed);
  return recents
      .where((recent) {
        final text = _comparable(recent.text);
        return text.startsWith(wanted) || text.contains(' $wanted');
      })
      .take(maxRecentSuggestions)
      .map((recent) => Suggestion.recent(recent.text))
      .toList();
}

/// [recents] first, then [answer]'s suggestions: once per text whatever its case, at most 8.
Suggestions withRecentSearches(Suggestions answer, List<Suggestion> recents) {
  final seen = <String>{};
  return Suggestions(
    suggestions: [
      ...recents,
      ...answer.suggestions,
    ].where((suggestion) => seen.add(_comparable(suggestion.text))).take(maxSuggestions).toList(),
    didYouMean: answer.didYouMean,
    place: answer.place,
  );
}

/// Lower case and single spaces, as the API compares texts. Dart has no Unicode normalisation
/// built in, so unlike the API's NFKC this leaves look-alike forms apart; it only matches what was
/// typed on this phone against what was typed on this phone.
String _comparable(String text) => singleSpaced(text).toLowerCase();

/// The text the user typed, and the app's language for the names (API-20.2 `lang`). A record, so
/// equal queries share one request.
typedef SuggestionQuery = ({String text, String languageCode});

/// GET /v1/search/suggestions. A signed-in user's request carries their token, so the answer has
/// their recent searches. Any failure answers no suggestions: SCR-MC-04 hides them silently and
/// search still works. Auto-disposed, and its request cancelled then, so a text typed past costs
/// nothing more (CS-42).
final suggestionsProvider = FutureProvider.autoDispose.family<Suggestions, SuggestionQuery>((
  ref,
  query,
) async {
  final cancelToken = CancelToken();
  ref.onDispose(cancelToken.cancel);
  final dio = ref.watch(dioProvider);
  // The answer holds the user's recents, so another user (signing in or out) asks again; a token
  // refresh, the same user, doesn't.
  final signedInUserId = ref.watch(
    sessionProvider.select((session) => session is SignedInSession ? session.user.id : null),
  );
  final Object? body;
  try {
    final token = signedInUserId == null
        ? null
        : await ref.read(sessionProvider.notifier).accessToken();
    final response = await dio.get<Object?>(
      '/v1/search/suggestions',
      queryParameters: {'q': query.text.trim(), 'lang': query.languageCode},
      options: Options(
        headers: {if (token != null) 'Authorization': 'Bearer $token'},
        receiveTimeout: _suggestionTimeout,
      ),
      cancelToken: cancelToken,
    );
    body = response.data;
  } on Exception {
    // Unreachable, failing, slow, or typed past: no suggestions, and the API's failures have their
    // own telemetry.
    return Suggestions.none;
  }
  return _suggestionsIn(body);
});

/// The suggestions in [body]; none for anything else. A field the app can't read is reported, so a
/// changed API shows up; a body that is not a JSON object at all (a proxy's page) is not.
Suggestions _suggestionsIn(Object? body) {
  if (body is! Map<String, dynamic>) return Suggestions.none;
  try {
    return Suggestions.fromJson(body);
  } on TypeError catch (error, stack) {
    reportError(error, stack, 'while reading the search suggestions');
    return Suggestions.none;
  } on FormatException catch (error, stack) {
    reportError(error, stack, 'while reading the search suggestions');
    return Suggestions.none;
  }
}
