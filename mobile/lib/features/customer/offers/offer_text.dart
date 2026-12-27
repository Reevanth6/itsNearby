import '../../../core/offers/public_offer.dart';
import '../../../core/search/search_values.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/hours_text.dart';
import '../results/rental_text.dart';
import 'fact_text.dart';

// What an offer's page says, apart from how it is drawn (ST-066 design §4 and §5), in the web's
// words. What the provider wrote is shown as it is.

/// The keys of a rental's terms and of a room's facts (ST-110, ST-114; migrations 0070, 0074).
abstract final class _Term {
  static const minimum = 'rental_min';
  static const minimumPeriod = 'rental_min_period';
  static const deposit = 'rental_deposit';
  static const drivingLicence = 'rental_driving_licence';
  static const idProof = 'rental_id_proof';
  static const addressProof = 'rental_address_proof';
  static const bring = 'rental_bring';
  static const sharing = 'stay_sharing';

  /// Said by the page in words of its own, so never a second time under "Details".
  static bool isTerm(String key) => key.startsWith('rental_') || key.startsWith('stay_');
}

const _yes = 'true';

/// A rental's or a room's terms, each null or empty where nobody said.
class RentalTerms {
  const RentalTerms({
    required this.sharing,
    required this.included,
    required this.minimum,
    required this.deposit,
    required this.bring,
  });

  /// "Two people share it".
  final String? sharing;
  final List<String> included;

  /// "1 day".
  final String? minimum;
  final String? deposit;
  final List<String> bring;

  bool get isEmpty =>
      sharing == null && included.isEmpty && minimum == null && deposit == null && bring.isEmpty;
}

RentalTerms rentalTermsOf(AppLocalizations strings, OfferDetail detail) {
  final attributes = detail.attributes;
  final count = int.tryParse(attributes[_Term.minimum] ?? '');
  final period = byApiName(RentalPeriod.values, attributes[_Term.minimumPeriod]);
  return RentalTerms(
    sharing: switch (attributes[_Term.sharing]) {
      'SINGLE' => strings.offerStaySingle,
      'DOUBLE' => strings.offerStayDouble,
      'TRIPLE' => strings.offerStayTriple,
      'FOUR_OR_MORE' => strings.offerStayFourOrMore,
      _ => null,
    },
    included: [
      for (final inclusion in detail.offer.rental?.stay?.included ?? const <StayInclusion>[])
        inclusionText(strings, inclusion),
    ],
    minimum: count == null || count < 1 || period == null
        ? null
        : rentalTimeText(strings, (count: count, period: period)),
    deposit: attributes[_Term.deposit],
    bring: [
      if (attributes[_Term.drivingLicence] == _yes) strings.offerRentalDrivingLicence,
      if (attributes[_Term.idProof] == _yes) strings.offerRentalIdProof,
      if (attributes[_Term.addressProof] == _yes) strings.offerRentalAddressProof,
      ?attributes[_Term.bring],
    ],
  );
}

/// Whether [detail] has details that aren't a rental's own terms.
bool hasDetails(OfferDetail detail) => detail.attributes.keys.any((key) => !_Term.isTerm(key));

/// The details in the category's order, with its labels and units. A key the category doesn't
/// define isn't said, nor a code without words: a code means nothing to a customer (U-9).
List<({String label, String value})> offerFacts(
  AppLocalizations strings,
  OfferDetail detail,
  OfferCategory category,
) => [
  for (final attribute in category.attributes)
    if (!_Term.isTerm(attribute.key))
      if (detail.attributes[attribute.key] case final raw?)
        if (_valueText(strings, attribute, raw) case final value?)
          (label: attribute.label, value: value),
];

String? _valueText(AppLocalizations strings, AttributeLabel attribute, String raw) =>
    switch (attribute.kind) {
      AttributeKind.boolean => raw == _yes ? strings.offerYes : strings.offerNo,
      AttributeKind.choice => attribute.choices[raw],
      _ => switch (attribute.unit) {
        final unit? => strings.offerValueWithUnit(raw, unit),
        null => raw,
      },
    };

/// "Sold by", "Provided by", "Rented by", "Run by".
String sellerHeading(AppLocalizations strings, OfferDetail detail) {
  final rental = detail.offer.rental;
  if (rental?.stay != null) return strings.offerRunBy;
  if (rental != null) return strings.offerRentedBy;
  return detail.isService ? strings.offerProvidedBy : strings.offerSoldBy;
}

/// The description in the app's language, else the other one.
String? descriptionOf(OfferDetail detail, String localeName) => localeName == 'kn'
    ? detail.descriptionKn ?? detail.description
    : detail.description ?? detail.descriptionKn;

/// "Service details: Confirmed 2 days ago"; null for a product, or when it can't be told.
String? serviceConfirmedText(AppLocalizations strings, OfferDetail detail, DateTime now) {
  final service = detail.serviceDetails;
  if (service == null) return null;
  final confirmed = service.freshness == Freshness.stale
      ? strings.trustNotRecentlyConfirmed
      : confirmedText(strings, service.confirmedAt, service.freshness, now);
  return confirmed == null ? null : strings.offerServiceConfirmed(confirmed);
}

/// Beside a rental's state on its page: when its owner last said it, or to call. What can't be
/// taken as current says to call (DEC-086).
String rentalNote(AppLocalizations strings, CardRental rental, DateTime now) {
  final confirmedAt = rental.confirmedAt;
  if (rental.state == RentalState.notConfirmed || rental.state == RentalState.dueBack) {
    final at = confirmedAt == null ? null : DateTime.tryParse(confirmedAt);
    final days = at == null ? 0 : now.difference(at).inDays;
    return rental.state == RentalState.dueBack || days < 1
        ? strings.offerCallToCheck
        : strings.offerLastConfirmedDays(days);
  }
  return confirmedAgoText(strings, confirmedAt, now) ?? strings.offerCallToCheck;
}

/// "Monday, Wednesday" and "6:00 PM – 7:00 PM · Adults · Beginner".
({String days, String times}) batchText(AppLocalizations strings, OfferBatch batch) {
  final localeName = strings.localeName;
  final from = clockText(localeName, batch.startTime);
  final to = clockText(localeName, batch.endTime);
  return (
    days: batch.days.map((day) => dayName(localeName, day)).join(', '),
    times: [
      '$from – $to',
      ?_ageText(strings, batch.ageGroup),
      ?_levelText(strings, batch.level),
    ].join(' · '),
  );
}

String? _ageText(AppLocalizations strings, String? code) => switch (code) {
  'UNDER_5' => strings.offerAgeUnder5,
  'AGE_5_TO_12' => strings.offerAge5To12,
  'AGE_13_TO_17' => strings.offerAge13To17,
  'ADULTS' => strings.offerAgeAdults,
  'ALL_AGES' => strings.offerAgeAll,
  // A code of a newer API is left out.
  _ => null,
};

String? _levelText(AppLocalizations strings, String? code) => switch (code) {
  'BEGINNER' => strings.offerLevelBeginner,
  'INTERMEDIATE' => strings.offerLevelIntermediate,
  'ADVANCED' => strings.offerLevelAdvanced,
  'ALL_LEVELS' => strings.offerLevelAll,
  _ => null,
};
