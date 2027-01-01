import '../error_reporting.dart';
import '../shape.dart';
import 'card_contact.dart';
import 'card_facts.dart';
import 'card_hours.dart';
import 'card_rental.dart';
import 'search_values.dart';

export 'card_contact.dart' show CardContact;
export 'card_facts.dart' hide cardPriceOf, cardStockOf;
export 'card_hours.dart' hide cardHoursOf;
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

class CardRating {
  const CardRating({required this.average, required this.count});

  final num average;
  final int count;
}

class ResultCard {
  const ResultCard({
    required this.key,
    required this.kind,
    required this.group,
    required this.title,
    required this.branchId,
    required this.categories,
    required this.isVerifiedProvider,
    required this.isManaged,
    this.offerId,
    this.shopName,
    this.localityName,
    this.brand,
    this.model,
    this.distanceKm,
    this.isLocationApproximate = false,
    this.coversYourArea = false,
    this.isStay = false,
    this.hasPhone = true,
    this.price,
    this.stock,
    this.rental,
    this.disclaimer,
    this.rating,
    this.hours,
    this.contact,
  });

  /// One per result of a search: the offer's id, or the branch's id, with the kind.
  final String key;
  final ResultKind kind;
  final ResultGroup group;

  /// An offer's title, or the branch's name.
  final String title;
  final String? brand;
  final String? model;
  final String branchId;

  /// An exact offer's, whose own page the card opens (DEC-073 item 1); null for a business.
  final String? offerId;

  /// Who sells an offer; null where [title] is already the business.
  final String? shopName;
  final String? localityName;

  /// Straight-line; always null for a service-area-only provider (LOC-05.1).
  final num? distanceKm;

  /// The shop's point came from its address, not its owner's GPS, so the distance is shown as
  /// "~2.4 km" (01 §4.4, ST-051 UX §12). False whenever there is no distance.
  final bool isLocationApproximate;

  /// A service area covers the origin: "Serves your area" in place of a distance.
  final bool coversYourArea;

  /// A PG, hostel or service apartment (ST-114): with no distance, to call for its address.
  final bool isStay;

  /// There is a number to call, though a guest isn't told which (BUG-035).
  final bool hasPhone;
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

  /// Null when its hours aren't known, and for a potential seller.
  final CardHours? hours;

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

/// DEC-110: what was [typed] found nothing, so the API searched for [shown] and found these.
class OtherWords {
  const OtherWords({required this.typed, required this.shown});

  final String typed;
  final String shown;
}

class SearchPage {
  const SearchPage({
    required this.radiusKm,
    required this.cards,
    required this.nextCursor,
    required this.notices,
    this.otherWords,
    this.placeFromQuery,
    this.didYouMean,
    this.rental,
    this.radiusExpandedFromKm,
  });

  /// Null when the results are for what was typed.
  final OtherWords? otherWords;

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
  final cards = cardsIn(answer['results'] as List<dynamic>);
  if (cards == null) return null;
  return SearchPage(
    otherWords: switch (query) {
      {'raw': final String typed, 'searchedFor': final String shown} when shown.isNotEmpty =>
        OtherWords(typed: typed, shown: shown),
      _ => null,
    },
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

/// The cards of an answer's [results]. One of another shape is left out and reported; null when
/// every one was, so that it is never shown as "none".
List<ResultCard>? cardsIn(List<dynamic> results) {
  final cards = results.map(_cardOf).nonNulls.toList();
  if (cards.length == results.length) return cards;
  _report('Search results left out, unexpected shape: ${results.length - cards.length}');
  return cards.isEmpty ? null : cards;
}

/// The first field of the envelope that isn't as 03 §4.7 says, or null when all are.
String? _wrongEnvelopeField(Object? body) {
  if (body is! Map<String, dynamic>) return 'body';
  if (body['results'] is! List<dynamic>) return 'results';
  if (body['nextCursor'] is! String?) return 'nextCursor';
  if (body['notices'] is! List<dynamic>) return 'notices';
  final location = body['location'];
  if (location is! Map<String, dynamic> || !isNonNegative(location['radiusKm'])) {
    return 'location.radiusKm';
  }
  if (!isOptional(location['radiusExpandedFromKm'], isNonNegative)) {
    return 'location.radiusExpandedFromKm';
  }
  final query = body['query'];
  if (query is! Map<String, dynamic>) return 'query';
  if (!isOptional(query['interpretedLocation'], _isNamed)) return 'query.interpretedLocation';
  if (!isOptional(query['didYouMean'], _isDidYouMean)) return 'query.didYouMean';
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
  if (!isText(title) || !isText(id) || !isText(branchId) || !_hasValidDetails(value)) {
    return null;
  }
  final distanceKm = _distanceOf(value);
  final card = ResultCard(
    key: '${kind.apiName}:$id',
    kind: kind,
    group: _groupOf(kind, value['group']),
    title: title as String,
    brand: textOrNull(value['brand']),
    model: textOrNull(value['model']),
    branchId: branchId as String,
    offerId: isOffer ? id as String : null,
    shopName: isOffer ? textOrNull(value['name']) : null,
    localityName: textOrNull(value['localityName']),
    distanceKm: distanceKm,
    isLocationApproximate: distanceKm != null && value['isLocationApproximate'] == true,
    coversYourArea: value['coversYourArea'] == true,
    isStay: value['isStay'] == true,
    // Absent from an older API: it may have one.
    hasPhone: value['hasPhone'] != false,
    categories: [
      for (final category in value['categories'] as List<dynamic>)
        CardCategory(id: category['id'] as String, name: category['name'] as String),
    ],
    price: cardPriceOf(value['price']),
    stock: cardStockOf(value['stock']),
    rental: isOffer ? cardRentalOf(value['rental']) : null,
    disclaimer: textOrNull(value['disclaimer']),
    isVerifiedProvider: value['isVerifiedProvider'] as bool,
    isManaged: value['managementStatus'] == 'MANAGED',
    rating: _ratingOf(value['rating']),
    hours: kind == ResultKind.potentialSeller ? null : cardHoursOf(value),
    contact: cardContactOf(value),
  );
  return kind == ResultKind.potentialSeller ? _withoutOfferDetails(card) : card;
}

/// The API's heading for a card; its kind's when the API names none the app has, as a page kept
/// from before DEC-117 does. A shop that may sell it is never under another one (SRCH-05.1).
ResultGroup _groupOf(ResultKind kind, Object? group) => switch (kind) {
  ResultKind.exactOffer => byApiName(ResultGroup.values, group) ?? ResultGroup.named,
  ResultKind.provider => byApiName(ResultGroup.values, group) ?? ResultGroup.business,
  ResultKind.potentialSeller => ResultGroup.maySell,
};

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
    group: card.group,
    title: card.title,
    branchId: card.branchId,
    localityName: card.localityName,
    distanceKm: card.distanceKm,
    isLocationApproximate: card.isLocationApproximate,
    coversYourArea: card.coversYourArea,
    isStay: card.isStay,
    hasPhone: card.hasPhone,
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
    isOptional(card['distanceKm'], isNonNegative) &&
    isOptional(card['isLocationApproximate'], (value) => value is bool) &&
    isOptional(card['coversYourArea'], (value) => value is bool) &&
    card['categories'] is List<dynamic> &&
    (card['categories'] as List<dynamic>).every(_isCategory) &&
    isOptional(card['price'], (price) => cardPriceOf(price) != null) &&
    isOptional(card['stock'], (stock) => cardStockOf(stock) != null) &&
    isOptional(card['rating'], _isRating) &&
    card['isVerifiedProvider'] is bool &&
    _managementStatuses.contains(card['managementStatus']);

CardRating? _ratingOf(Object? value) => switch (value) {
  {'platform': {'avg': final num average, 'count': final int count}} => CardRating(
    average: average,
    count: count,
  ),
  _ => null,
};

bool _isRating(Object? value) => switch (value) {
  {'platform': {'avg': final num average, 'count': final int count}} =>
    isNonNegative(average) && average <= _maxStars && count > 0,
  _ => false,
};

bool _isCategory(Object? value) =>
    value is Map<String, dynamic> && isText(value['id']) && isText(value['name']);

bool _isNamed(Object? value) => value is Map<String, dynamic> && isText(value['name']);

bool _isDidYouMean(Object? value) =>
    value is Map<String, dynamic> &&
    byApiName(DidYouMeanKind.values, value['kind']) != null &&
    isText(value['id']) &&
    isText(value['name']);

void _report(String what) =>
    reportError(FormatException(what), StackTrace.current, _readingContext);
