import '../location/location.dart';

// What a search is on the phone (ST-036 design §3): the route carries it, every control makes a
// new one, and with the language and who asks it keys the screen's list.

/// LOC-03: the radius chip's choices; none chosen is Auto (the API's ladder).
const searchRadiiKm = [5, 10, 20, 50];

/// A category the search is filtered to, with its name for the header.
class SearchCategory {
  const SearchCategory({required this.id, required this.name});

  final String id;
  final String name;

  /// By id only: the name is for the header, and the same category is the same search.
  @override
  bool operator ==(Object other) => other is SearchCategory && other.id == id;

  @override
  int get hashCode => id.hashCode;
}

/// A search: its text (empty for a category's results), its category, the radius chosen (null for
/// Auto) and the origin sent (null only when the text may name a place, design §2).
class ResultsQuery {
  const ResultsQuery({required this.text, this.category, this.radiusKm, this.origin});

  final String text;
  final SearchCategory? category;
  final int? radiusKm;
  final GeoPoint? origin;

  /// The same search from another radius (LOC-03.1: a chosen radius disables the ladder).
  ResultsQuery withRadius(int? radiusKm) =>
      ResultsQuery(text: text, category: category, radiusKm: radiusKm, origin: origin);

  /// The same search from another origin.
  ResultsQuery withOrigin(GeoPoint origin) =>
      ResultsQuery(text: text, category: category, radiusKm: radiusKm, origin: origin);

  @override
  bool operator ==(Object other) =>
      other is ResultsQuery &&
      other.text == text &&
      other.category == category &&
      other.radiusKm == radiusKm &&
      other.origin == origin;

  @override
  int get hashCode => Object.hash(text, category, radiusKm, origin);
}

/// The list's key: the search, the language its names come in, and who asks (null for a guest), so
/// another user never sees the previous one's list (design §6).
class SearchKey {
  const SearchKey({required this.query, required this.languageCode, required this.userId});

  final ResultsQuery query;
  final String languageCode;
  final String? userId;

  @override
  bool operator ==(Object other) =>
      other is SearchKey &&
      other.query == query &&
      other.languageCode == languageCode &&
      other.userId == userId;

  @override
  int get hashCode => Object.hash(query, languageCode, userId);
}
