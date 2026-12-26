import '../error_reporting.dart';
import 'card_contact.dart';
import 'card_rental.dart';
import 'search_values.dart';

export 'card_contact.dart' show CardContact;
export 'card_rental.dart' hide cardRentalOf;
export 'search_values.dart';

// What the results screen shows of an API-20.1 answer (03 §4.7), checked field by field before
// anything is shown (CS-17), as the web's search-answer.ts: an answer of another shape is refused,
// one odd card is left out. SRCH-05.1 and LOC-05.1 hold here whatever the API sends.

const _locationTypes = {'STOREFRONT', 'SERVICE_AREA_ONLY', 'HYBRID'};
const _managementStatuses = {'MANAGED', 'UNMANAGED', 'NEVER_MANAGED'};
const _serviceAreaOnly = 'SERVICE_AREA_ONLY';
const _maxStars = 5;
const _readingContext = 'while reading a search answer';

class CardCategory {
  const CardCategory({required this.id, required this.name});

  final String id;
  final String name;
}

/// A price by its type: [amountInr] is null only for a quote, which never shows a figure.
class CardPrice {
  const CardPrice({
    required this.type,
    required this.amountInr,
    required this.confirmedAt,
    required this.freshness,
    this.unit,
  });

  final PriceType type;
  final num? amountInr;

  /// What it is for, in the provider's words: "day", "kg". Null for a single price.
  final String? unit;
  final String? confirmedAt;
  final Freshness freshness;
}

class CardStock {
  const CardStock({required this.status, required this.confirmedAt, required this.freshness});

  final StockStatus status;
  final String? confirmedAt;
  final Freshness freshness;
}

class CardRating {
  const CardRating({required this.average, required this.count});

  final num average;
  final int count;
}

class ResultCard {
  const ResultCard({
    required this.key,
    required this.kind,
    required this.title,
    required this.branchId,
    required this.categories,
    required this.isVerifiedProvider,
    required this.isManaged,
    this.brand,
    this.model,
    this.distanceKm,
    this.isLocationApproximate = false,
    this.coversYourArea = false,
    this.isStay = false,
    this.price,
    this.stock,
    this.rental,
    this.disclaimer,
    this.rating,
    this.contact,
  });

  /// One per result of a search: the offer's id, or the branch's id, with the kind.
  final String key;
  final ResultKind kind;

  /// An offer's title, or the branch's name.
  final String title;
  final String? brand;
  final String? model;
  final String branchId;

  /// Straight-line; always null for a service-area-only provider (LOC-05.1).
  final num? distanceKm;

  /// The shop's point came from its address, not its owner's GPS, so the distance is shown as
  /// "~2.4 km" (01 §4.4, ST-051 UX §12). False whenever there is no distance.
  final bool isLocationApproximate;

  /// A service area covers the origin: "Serves your area" in place of a distance.
  final bool coversYourArea;

  /// A PG, hostel or service apartment (ST-114): with no distance, to call for its address.
  final bool isStay;
  final List<CardCategory> categories;
  final CardPrice? price;
  final CardStock? stock;

  /// Only on a rental offer's card (ST-112).
  final CardRental? rental;

  /// A potential seller's "Product availability not confirmed", in the answer's language.
  final String? disclaimer;
  final bool isVerifiedProvider;

  /// False for a listing its owner doesn't manage: its details may be out of date.
  final bool isManaged;
  final CardRating? rating;

  /// Call and Directions on the card; null for a potential seller or a closed business.
  final CardContact? contact;
}

class DidYouMean {
  const DidYouMean({required this.kind, required this.id, required this.name});

  final DidYouMeanKind kind;
  final String id;
  final String name;
}

/// The query asks to rent something (ST-113, RENT-09): a house, flat or room, or what [category],
/// by the API's name of it, rents out.
class RentalSearch {
  const RentalSearch.home() : category = null;
  const RentalSearch.item(String this.category);

  /// Null for a home.
  final String? category;
}

class SearchPage {
  const SearchPage({
    required this.radiusKm,
    required this.cards,
    required this.nextCursor,
    required this.notices,
    this.placeFromQuery,
    this.didYouMean,
    this.rental,
    this.radiusExpandedFromKm,
  });

  /// A place named in the query, applied as the origin (SRCH-03.1).
  final String? placeFromQuery;
  final DidYouMean? didYouMean;
  final RentalSearch? rental;
  final num radiusKm;

  /// The radius the ladder started from when it widened (LOC-03.1), else null.
  final num? radiusExpandedFromKm;
  final List<ResultCard> cards;
  final String? nextCursor;
  final List<SearchNotice> notices;
}

/// The page of an answer, or null when its envelope has another shape (reported with the field's
/// name, never its value). A card of another shape is left out and reported; an answer whose every
/// card was left out is refused too, so it is never shown as "no results".
SearchPage? searchPageOf(Object? body) {
  final wrongField = _wrongEnvelopeField(body);
  if (wrongField != null) {
    _report('Search answered an unexpected shape: $wrongField');
    return null;
  }
  final answer = body as Map<String, dynamic>;
  final location = answer['location'] as Map<String, dynamic>;
  final query = answer['query'] as Map<String, dynamic>;
  final results = answer['results'] as List<dynamic>;
  final cards = results.map(_cardOf).nonNulls.toList();
  if (cards.length < results.length) {
    _report('Search results left out, unexpected shape: ${results.length - cards.length}');
    if (cards.isEmpty) return null;
  }
  return SearchPage(
    placeFromQuery: switch (query['interpretedLocation']) {
      {'name': final String name} => name,
      _ => null,
    },
    didYouMean: _didYouMeanOf(query['didYouMean']),
    rental: switch (query) {
      {'rental': 'HOME'} => const RentalSearch.home(),
      {'rental': 'ITEM', 'interpretedCategory': {'name': final String name}} when name.isNotEmpty =>
        RentalSearch.item(name),
      // Another kind has no words here: a search like any other.
      _ => null,
    },
    radiusKm: location['radiusKm'] as num,
    radiusExpandedFromKm: location['radiusExpandedFromKm'] as num?,
    cards: cards,
    nextCursor: answer['nextCursor'] as String?,
    notices: (answer['notices'] as List<dynamic>)
        .map((notice) => byApiName(SearchNotice.values, notice))
        .nonNulls
        .toList(),
  );
}

/// The first field of the envelope that isn't as 03 §4.7 says, or null when all are.
String? _wrongEnvelopeField(Object? body) {
  if (body is! Map<String, dynamic>) return 'body';
  if (body['results'] is! List<dynamic>) return 'results';
  if (body['nextCursor'] is! String?) return 'nextCursor';
  if (body['notices'] is! List<dynamic>) return 'notices';
  final location = body['location'];
  if (location is! Map<String, dynamic> || !_isNonNegative(location['radiusKm'])) {
    return 'location.radiusKm';
  }
  if (!_isOptional(location['radiusExpandedFromKm'], _isNonNegative)) {
    return 'location.radiusExpandedFromKm';
  }
  final query = body['query'];
  if (query is! Map<String, dynamic>) return 'query';
  if (!_isOptional(query['interpretedLocation'], _isNamed)) return 'query.interpretedLocation';
  if (!_isOptional(query['didYouMean'], _isDidYouMean)) return 'query.didYouMean';
  return null;
}

DidYouMean? _didYouMeanOf(Object? value) => switch (value) {
  {'kind': final String kind, 'id': final String id, 'name': final String name} => DidYouMean(
    kind: byApiName(DidYouMeanKind.values, kind)!,
    id: id,
    name: name,
  ),
  _ => null,
};

/// A card as 03 §4.7 says, or null for any other shape.
ResultCard? _cardOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  final kind = byApiName(ResultKind.values, value['resultKind']);
  if (kind == null) return null;
  final isOffer = kind == ResultKind.exactOffer;
  final title = isOffer ? value['title'] : value['name'];
  final id = isOffer ? value['offerId'] : value['branchId'];
  final branchId = value['branchId'];
  if (!_isText(title) || !_isText(id) || !_isText(branchId) || !_hasValidDetails(value)) {
    return null;
  }
  final distanceKm = _distanceOf(value);
  final card = ResultCard(
    key: '${kind.apiName}:$id',
    kind: kind,
    title: title as String,
    brand: _textOrNull(value['brand']),
    model: _textOrNull(value['model']),
    branchId: branchId as String,
    distanceKm: distanceKm,
    isLocationApproximate: distanceKm != null && value['isLocationApproximate'] == true,
    coversYourArea: value['coversYourArea'] == true,
    isStay: value['isStay'] == true,
    categories: [
      for (final category in value['categories'] as List<dynamic>)
        CardCategory(id: category['id'] as String, name: category['name'] as String),
    ],
    price: _priceOf(value['price']),
    stock: _stockOf(value['stock']),
    rental: isOffer ? cardRentalOf(value['rental']) : null,
    disclaimer: _textOrNull(value['disclaimer']),
    isVerifiedProvider: value['isVerifiedProvider'] as bool,
    isManaged: value['managementStatus'] == 'MANAGED',
    rating: _ratingOf(value['rating']),
    contact: cardContactOf(value),
  );
  return kind == ResultKind.potentialSeller ? _withoutOfferDetails(card) : card;
}

/// SRCH-05.1 holds on the phone whatever the API sends: a potential seller never shows a price,
/// stock, brand or model.
ResultCard _withoutOfferDetails(ResultCard card) {
  if (card.price == null && card.stock == null && card.model == null && card.brand == null) {
    return card;
  }
  _report("A potential seller's card carried offer details; they are not shown");
  return ResultCard(
    key: card.key,
    kind: card.kind,
    title: card.title,
    branchId: card.branchId,
    distanceKm: card.distanceKm,
    isLocationApproximate: card.isLocationApproximate,
    coversYourArea: card.coversYourArea,
    isStay: card.isStay,
    categories: card.categories,
    disclaimer: card.disclaimer,
    isVerifiedProvider: card.isVerifiedProvider,
    isManaged: card.isManaged,
    rating: card.rating,
  );
}

/// LOC-05.1 holds on the phone whatever the API sends: a service-area-only provider never shows a
/// distance, which would lead towards a private address.
num? _distanceOf(Map<String, dynamic> card) {
  final distanceKm = card['distanceKm'] as num?;
  if (card['locationType'] != _serviceAreaOnly || distanceKm == null) return distanceKm;
  _report("A service-area provider's card carried a distance; it is not shown");
  return null;
}

bool _hasValidDetails(Map<String, dynamic> card) =>
    _locationTypes.contains(card['locationType']) &&
    _isOptional(card['distanceKm'], _isNonNegative) &&
    _isOptional(card['isLocationApproximate'], (value) => value is bool) &&
    _isOptional(card['coversYourArea'], (value) => value is bool) &&
    card['categories'] is List<dynamic> &&
    (card['categories'] as List<dynamic>).every(_isCategory) &&
    _isOptional(card['price'], _isPrice) &&
    _isOptional(card['stock'], _isStock) &&
    _isOptional(card['rating'], _isRating) &&
    card['isVerifiedProvider'] is bool &&
    _managementStatuses.contains(card['managementStatus']);

CardPrice? _priceOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  final type = byApiName(PriceType.values, value['type'])!;
  return CardPrice(
    type: type,
    // A quote never shows a number, whatever came with it.
    amountInr: type == PriceType.quote ? null : value['amount'] as num,
    confirmedAt: _textOrNull(value['confirmedAt']),
    freshness: byApiName(Freshness.values, value['freshness'])!,
    unit: _textOrNull(value['unit']),
  );
}

CardStock? _stockOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  return CardStock(
    status: byApiName(StockStatus.values, value['status'])!,
    confirmedAt: _textOrNull(value['confirmedAt']),
    freshness: byApiName(Freshness.values, value['freshness'])!,
  );
}

CardRating? _ratingOf(Object? value) => switch (value) {
  {'platform': {'avg': final num average, 'count': final int count}} => CardRating(
    average: average,
    count: count,
  ),
  _ => null,
};

bool _isPrice(Object? value) {
  if (value is! Map<String, dynamic>) return false;
  final type = byApiName(PriceType.values, value['type']);
  return type != null &&
      // 01 §5.2: only a quote has no amount; a fixed price without a figure can't be shown.
      (type == PriceType.quote || _isNonNegative(value['amount'])) &&
      _isOptional(value['confirmedAt'], _isText) &&
      byApiName(Freshness.values, value['freshness']) != null;
}

bool _isStock(Object? value) =>
    value is Map<String, dynamic> &&
    byApiName(StockStatus.values, value['status']) != null &&
    _isOptional(value['confirmedAt'], _isText) &&
    byApiName(Freshness.values, value['freshness']) != null;

bool _isRating(Object? value) => switch (value) {
  {'platform': {'avg': final num average, 'count': final int count}} =>
    _isNonNegative(average) && average <= _maxStars && count > 0,
  _ => false,
};

bool _isCategory(Object? value) =>
    value is Map<String, dynamic> && _isText(value['id']) && _isText(value['name']);

bool _isNamed(Object? value) => value is Map<String, dynamic> && _isText(value['name']);

bool _isDidYouMean(Object? value) =>
    value is Map<String, dynamic> &&
    byApiName(DidYouMeanKind.values, value['kind']) != null &&
    _isText(value['id']) &&
    _isText(value['name']);

/// A finite number that isn't negative: a distance, a radius, an amount, a rating. JSON can hold
/// 1e400, which Dart reads as infinity.
bool _isNonNegative(Object? value) => value is num && value.isFinite && value >= 0;

bool _isText(Object? value) => value is String && value.isNotEmpty;

/// Absent, null, or as [isValid] says: the API leaves out what a card doesn't carry.
bool _isOptional(Object? value, bool Function(Object? present) isValid) =>
    value == null || isValid(value);

String? _textOrNull(Object? value) => _isText(value) ? value as String : null;

void _report(String what) =>
    reportError(FormatException(what), StackTrace.current, _readingContext);
