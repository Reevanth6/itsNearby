import '../error_reporting.dart';
import '../search/card_facts.dart';
import '../search/card_rental.dart';
import '../search/search_values.dart';
import '../shape.dart';
import 'public_offer.dart';

// The public offer answers read field by field (CS-17), as the web's public-offers.ts and
// offer-detail.ts. An offer of another shape is left out of a list and reported; the detail is
// refused (a FormatException naming the field, never its value). What the provider wrote is shown
// as text only.

/// API-21.1's preview holds at most this many, so a full one may not be all (060 §12).
const offersPreviewSize = 10;

const _dayCodes = ['MON', 'TUE', 'WED', 'THU', 'FRI', 'SAT', 'SUN'];
final _clock = RegExp(r'^([01]\d|2[0-3]):[0-5]\d$');

OffersPreview offersPreviewOf(Object? value) {
  final sent = value is List<dynamic> ? value.length : null;
  final offers = _offersOf(value);
  return OffersPreview(
    offers: offers,
    mayHaveMore: sent != null && sent >= offersPreviewSize,
    isUnreadable: sent == null || (sent > 0 && offers.isEmpty),
  );
}

/// API-21.2's page; one whose offers are all of another shape is refused, never an empty list.
OffersPage offersPageOf(Map<String, dynamic> json) {
  final items = json['items'];
  if (items is! List<dynamic>) throw const FormatException('OffersPage.items');
  final offers = _offersOf(items);
  if (items.isNotEmpty && offers.isEmpty) throw const FormatException('OffersPage.items');
  return OffersPage(offers: offers, nextCursor: textOrNull(json['nextCursor']));
}

/// API-21.3's answer: one without a readable offer, category or business is refused.
OfferDetail offerDetailOf(Map<String, dynamic> json) {
  final offer = _offerOf(json) ?? (throw const FormatException('OfferDetail.offer'));
  final price = json['price'] as Map<String, dynamic>;
  final mrp = price['mrp'];
  final attributes = json['attributes'];
  final batches = json['batches'];
  return OfferDetail(
    offer: offer,
    categoryId: _text(json, 'categoryId', 'OfferDetail.categoryId'),
    seller: _sellerOf(json['branch']),
    attributes: {
      if (attributes is Map<String, dynamic>)
        for (final MapEntry(:key, :value) in attributes.entries)
          if (isText(value) || value is num || value is bool) key: '$value',
    },
    batches: [if (batches is List<dynamic>) ...batches.map(_batchOf).nonNulls],
    mrpInr: offer.price.type != PriceType.quote && isNonNegative(mrp) && mrp != 0
        ? mrp as num
        : null,
    description: textOrNull(json['description']),
    descriptionKn: textOrNull(json['descriptionKn']),
    serviceDetails: switch (json['serviceDetails']) {
      {'freshness': final Object? sent, 'confirmedAt': final Object? confirmedAt} =>
        switch (byApiName(Freshness.values, sent)) {
          final Freshness freshness => (confirmedAt: textOrNull(confirmedAt), freshness: freshness),
          null => null,
        },
      _ => null,
    },
  );
}

/// The category's name and labels; an attribute of another shape is left out.
OfferCategory offerCategoryOf(Map<String, dynamic> json) {
  final attributes = json['attributes'];
  if (attributes is! List<dynamic>) throw const FormatException('OfferCategory.attributes');
  return OfferCategory(
    name: _text(json, 'name', 'OfferCategory.name'),
    attributes: attributes.map(_attributeOf).nonNulls.toList(),
  );
}

List<PublicOffer> _offersOf(Object? value) {
  if (value is! List<dynamic>) return const [];
  final offers = value.map(_offerOf).nonNulls.toList();
  if (offers.length < value.length) {
    reportError(
      FormatException('Offers left out, unexpected shape: ${value.length - offers.length}'),
      StackTrace.current,
      'while reading a business\'s offers',
    );
  }
  return offers;
}

PublicOffer? _offerOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  final price = cardPriceOf(value['price']);
  if (!isText(value['id']) || !isText(value['title']) || price == null) return null;
  final validUntil = value['validUntil'];
  final availability = value['availability'];
  return PublicOffer(
    id: value['id'] as String,
    slug: textOrNull(value['slug']),
    title: value['title'] as String,
    brand: textOrNull(value['brand']),
    model: textOrNull(value['model']),
    price: price,
    stock: cardStockOf(value['stock']),
    validUntil: validUntil is String ? DateTime.tryParse(validUntil) : null,
    // One field on a search card, two here (ST-111, ST-114).
    rental: cardRentalOf(
      availability is Map<String, dynamic>
          ? {...availability, 'stay': value['stay']}
          : availability,
    ),
  );
}

OfferSeller _sellerOf(Object? value) {
  if (value is! Map<String, dynamic>) throw const FormatException('OfferDetail.branch');
  return OfferSeller(
    id: _text(value, 'id', 'OfferDetail.branch.id'),
    slug: _text(value, 'slug', 'OfferDetail.branch.slug'),
    name: _text(value, 'name', 'OfferDetail.branch.name'),
    localityName: textOrNull(value['localityName']),
  );
}

OfferBatch? _batchOf(Object? value) => switch (value) {
  {
    'days': final List<dynamic> codes,
    'startTime': final String startTime,
    'endTime': final String endTime,
  }
      when _clock.hasMatch(startTime) &&
          _clock.hasMatch(endTime) &&
          codes.any(_dayCodes.contains) =>
    OfferBatch(
      days: [
        for (final (index, code) in _dayCodes.indexed)
          if (codes.contains(code)) index + 1,
      ],
      startTime: startTime,
      endTime: endTime,
      ageGroup: textOrNull(value['ageGroup']),
      level: textOrNull(value['level']),
      note: textOrNull(value['note']),
    ),
  _ => null,
};

AttributeLabel? _attributeOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  final kind = byApiName(AttributeKind.values, value['dataType']);
  if (kind == null || !isText(value['key']) || !isText(value['label'])) return null;
  final options = value['enumOptions'];
  return AttributeLabel(
    key: value['key'] as String,
    kind: kind,
    label: value['label'] as String,
    unit: textOrNull(value['unit']),
    choices: {
      if (options is List<dynamic>)
        for (final option in options)
          if (option case {'value': final String code, 'label': final String label}) code: label,
    },
  );
}

String _text(Map<String, dynamic> json, String key, String name) =>
    textOrNull(json[key]) ?? (throw FormatException(name));
