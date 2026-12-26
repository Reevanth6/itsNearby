import 'search_values.dart';

// A rental offer's card (ST-112, RENT-06; DEC-086, DEC-088), as the web's card-rental.ts: whether
// it can be had, as the API read it when it answered, and what its shop asks for.

/// DEC-086: what the owner said, or that it can't be taken as current.
enum RentalState with ApiNamed {
  available('AVAILABLE'),
  fromDate('FROM_DATE'),
  unavailable('UNAVAILABLE'),

  /// The day it was to be back has come, and the owner hasn't said that it is.
  dueBack('DUE_BACK'),

  /// Never said, or "available" longer ago than the API's window.
  notConfirmed('NOT_CONFIRMED');

  const RentalState(this.apiName);

  @override
  final String apiName;
}

/// The shortest rental's unit.
enum RentalPeriod with ApiNamed {
  hour('HOUR'),
  day('DAY'),
  week('WEEK'),
  month('MONTH');

  const RentalPeriod(this.apiName);

  @override
  final String apiName;
}

/// What a customer must bring, in the order the cards list them.
enum RentalPaper with ApiNamed {
  drivingLicence('DRIVING_LICENCE'),
  idProof('ID_PROOF'),
  addressProof('ADDRESS_PROOF');

  const RentalPaper(this.apiName);

  @override
  final String apiName;
}

/// Who can stay in a PG's room (ST-114, DEC-091).
enum StayGuests with ApiNamed {
  women('WOMEN'),
  men('MEN'),
  anyone('ANYONE');

  const StayGuests(this.apiName);

  @override
  final String apiName;
}

/// What a room's rent includes, in the order the cards list it.
enum StayInclusion with ApiNamed {
  food('FOOD'),
  wifi('WIFI'),
  ac('AC'),
  attachedBathroom('ATTACHED_BATHROOM'),
  laundry('LAUNDRY'),
  housekeeping('HOUSEKEEPING');

  const StayInclusion(this.apiName);

  @override
  final String apiName;
}

/// A kind of room (ST-114); [guests] is null for a service apartment, which isn't asked.
class CardStay {
  const CardStay({this.guests, this.included = const []});

  final StayGuests? guests;
  final List<StayInclusion> included;
}

class CardRental {
  const CardRental({
    required this.state,
    this.availableFrom,
    this.confirmedAt,
    this.shortest,
    this.papers = const [],
    this.stay,
  });

  final RentalState state;

  /// "yyyy-MM-dd" in India; with [RentalState.fromDate] and [RentalState.dueBack] only.
  final String? availableFrom;
  final String? confirmedAt;
  final ({int count, RentalPeriod period})? shortest;
  final List<RentalPaper> papers;

  /// Null for anything but a room.
  final CardStay? stay;
}

const _maxShortest = 999;
final _date = RegExp(r'^\d{4}-\d{2}-\d{2}$');

/// The card's rental; null for an offer that is none. What can't be read is left out, and then it
/// is not confirmed: never available (INV-06).
CardRental? cardRentalOf(Object? value) {
  if (value == null) return null;
  final rental = value is Map<String, dynamic> ? value : const <String, dynamic>{};
  final state = byApiName(RentalState.values, rental['state']) ?? RentalState.notConfirmed;
  final needsDate = state == RentalState.fromDate || state == RentalState.dueBack;
  final date = switch (rental['availableFrom']) {
    final String sent when _date.hasMatch(sent) && DateTime.tryParse(sent) != null => sent,
    _ => null,
  };
  final papers = rental['papers'];
  return CardRental(
    state: needsDate && date == null ? RentalState.notConfirmed : state,
    availableFrom: needsDate ? date : null,
    confirmedAt: switch (rental['confirmedAt']) {
      final String sent => sent,
      _ => null,
    },
    shortest: switch ((
      rental['minimum'],
      byApiName(RentalPeriod.values, rental['minimumPeriod']),
    )) {
      (final int count, final RentalPeriod period) when count >= 1 && count <= _maxShortest => (
        count: count,
        period: period,
      ),
      _ => null,
    },
    papers: [
      for (final paper in RentalPaper.values)
        if (papers is List<dynamic> && papers.contains(paper.apiName)) paper,
    ],
    stay: _stayOf(rental['stay']),
  );
}

CardStay? _stayOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  final included = value['included'];
  return CardStay(
    guests: byApiName(StayGuests.values, value['for']),
    included: [
      for (final inclusion in StayInclusion.values)
        if (included is List<dynamic> && included.contains(inclusion.apiName)) inclusion,
    ],
  );
}
