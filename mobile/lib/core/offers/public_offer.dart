import '../search/card_facts.dart';
import '../search/card_rental.dart';
import '../search/search_values.dart';

export '../search/card_facts.dart' hide cardPriceOf, cardStockOf;
export '../search/card_rental.dart' hide cardRentalOf;

// What a business sells, as customers see it (ST-066 design §3 to §5; API-21.1 to 21.3): read and
// checked by offer_reader.dart.

/// One product or service, as a business's page and list show it.
class PublicOffer {
  const PublicOffer({
    required this.id,
    required this.title,
    required this.price,
    this.slug,
    this.brand,
    this.model,
    this.stock,
    this.validUntil,
    this.rental,
  });

  final String id;

  /// The words of its web page's address (UX-WEB-02); null for the id alone.
  final String? slug;
  final String title;
  final String? brand;
  final String? model;
  final CardPrice price;

  /// Null for a service, and for a business that nobody manages.
  final CardStock? stock;
  final DateTime? validUntil;

  /// Whether a rental can be had, and who can stay in a room; null for every other item.
  final CardRental? rental;
}

/// API-21.1's preview. An answer that can't be read is [isUnreadable], never "nothing listed".
class OffersPreview {
  const OffersPreview({
    required this.offers,
    required this.mayHaveMore,
    required this.isUnreadable,
  });

  final List<PublicOffer> offers;
  final bool mayHaveMore;
  final bool isUnreadable;
}

/// API-21.2's page.
class OffersPage {
  const OffersPage({required this.offers, required this.nextCursor});

  final List<PublicOffer> offers;
  final String? nextCursor;
}

/// A class's batch, for information: nothing is booked here (08 G-3, D001).
class OfferBatch {
  const OfferBatch({
    required this.days,
    required this.startTime,
    required this.endTime,
    this.ageGroup,
    this.level,
    this.note,
  });

  /// ISO days, 1 = Monday, in the week's order.
  final List<int> days;
  final String startTime;
  final String endTime;

  /// The API's codes; the words are the screen's.
  final String? ageGroup;
  final String? level;
  final String? note;
}

/// The offer's business as API-21.3 names it: never an address, a point or a distance (LOC-05).
class OfferSeller {
  const OfferSeller({required this.id, required this.slug, required this.name, this.localityName});

  final String id;
  final String slug;
  final String name;
  final String? localityName;
}

/// API-21.3's answer.
class OfferDetail {
  const OfferDetail({
    required this.offer,
    required this.categoryId,
    required this.seller,
    required this.attributes,
    required this.batches,
    this.mrpInr,
    this.description,
    this.descriptionKn,
    this.serviceDetails,
  });

  final PublicOffer offer;
  final String categoryId;
  final OfferSeller seller;

  /// By key, as text; the category gives their labels and units.
  final Map<String, String> attributes;
  final List<OfferBatch> batches;

  /// A product's printed price (owner Q17); never on a quote.
  final num? mrpInr;
  final String? description;
  final String? descriptionKn;

  /// When a service's details were confirmed; null for a product.
  final ({String? confirmedAt, Freshness freshness})? serviceDetails;

  bool get isService => serviceDetails != null;
}

/// How an attribute's value is said.
enum AttributeKind with ApiNamed {
  text('TEXT'),
  number('NUMBER'),
  unitNumber('UNIT_NUMBER'),
  boolean('BOOLEAN'),
  choice('ENUM');

  const AttributeKind(this.apiName);

  @override
  final String apiName;
}

class AttributeLabel {
  const AttributeLabel({
    required this.key,
    required this.kind,
    required this.label,
    this.unit,
    this.choices = const {},
  });

  final String key;
  final AttributeKind kind;
  final String label;
  final String? unit;

  /// A choice's words by its code; a code without words isn't here.
  final Map<String, String> choices;
}

/// An offer's category, for its name and the labels of the offer's details.
class OfferCategory {
  const OfferCategory({required this.name, required this.attributes});

  final String name;

  /// In the category's order.
  final List<AttributeLabel> attributes;
}
