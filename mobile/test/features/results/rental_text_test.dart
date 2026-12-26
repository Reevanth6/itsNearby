import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:itsnearby/core/search/card_rental.dart';
import 'package:itsnearby/features/customer/results/rental_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

// ST-112 (RENT-06, DEC-086, DEC-088): a rental's words on a card, as the web's rental-text.ts.

final _en = lookupAppLocalizations(const Locale('en'));
final _kn = lookupAppLocalizations(const Locale('kn'));

/// 31 December 2026, 23:30 in India.
final _now = DateTime.utc(2026, 12, 31, 18);

String _state(RentalState state, {String? from, bool isKept = false, DateTime? now}) =>
    rentalStateText(
      _en,
      CardRental(state: state, availableFrom: from),
      now: now ?? _now,
      isKept: isKept,
    );

String? _asks(int? count, RentalPeriod period, List<RentalPaper> papers) => rentalAsksText(
  _en,
  CardRental(
    state: RentalState.available,
    shortest: count == null ? null : (count: count, period: period),
    papers: papers,
  ),
);

void main() {
  setUpAll(initializeDateFormatting);

  test('says each state, with its day', () {
    expect(_state(RentalState.available), 'Available now');
    expect(_state(RentalState.fromDate, from: '2026-12-31'), 'Available from 31 Dec');
    expect(_state(RentalState.unavailable), 'Not available for now');
    expect(_state(RentalState.dueBack, from: '2026-12-28'), 'Was due back on 28 Dec');
    expect(_state(RentalState.notConfirmed), 'Availability not recently confirmed');
  });

  test("a day has its year when it isn't this one in India", () {
    expect(_state(RentalState.fromDate, from: '2027-01-02'), 'Available from 2 Jan 2027');
    // Half an hour later it is 2027 in India, and still 2026 in UTC.
    final newYear = _now.add(const Duration(minutes: 30));
    expect(_state(RentalState.fromDate, from: '2027-01-02', now: newYear), 'Available from 2 Jan');
  });

  test('a page kept for offline never says a rental can be had (INV-06)', () {
    for (final state in RentalState.values) {
      expect(
        _state(state, from: '2026-12-28', isKept: true),
        'Availability not recently confirmed',
        reason: state.apiName,
      );
    }
  });

  test('says the shortest rental and the papers, whichever there are', () {
    expect(
      _asks(1, RentalPeriod.day, [RentalPaper.drivingLicence, RentalPaper.idProof]),
      'At least 1 day · Bring a driving licence and ID proof',
    );
    expect(
      _asks(null, RentalPeriod.day, RentalPaper.values),
      'Bring a driving licence, ID proof and address proof',
    );
    expect(_asks(null, RentalPeriod.day, [RentalPaper.addressProof]), 'Bring address proof');
    expect(_asks(3, RentalPeriod.hour, const []), 'At least 3 hours');
    expect(_asks(2, RentalPeriod.week, const []), 'At least 2 weeks');
    expect(_asks(1, RentalPeriod.month, const []), 'At least 1 month');
    expect(_asks(null, RentalPeriod.day, const []), isNull);
  });

  test('is in Kannada too (NFR-11.4)', () {
    const rental = CardRental(
      state: RentalState.fromDate,
      availableFrom: '2026-12-28',
      shortest: (count: 2, period: RentalPeriod.day),
      papers: [RentalPaper.drivingLicence, RentalPaper.idProof],
    );
    expect(rentalStateText(_kn, rental, now: _now, isKept: false), contains('ರಿಂದ ಲಭ್ಯ'));
    expect(rentalAsksText(_kn, rental), contains('ಚಾಲನಾ ಪರವಾನಗಿ ಮತ್ತು ಗುರುತಿನ ಪುರಾವೆ'));
  });

  test('says who can stay in a room, and first what its rent includes (ST-114)', () {
    CardRental room(StayGuests? guests, List<StayInclusion> included) => CardRental(
      state: RentalState.available,
      shortest: (count: 1, period: RentalPeriod.month),
      stay: CardStay(guests: guests, included: included),
    );

    expect(stayGuestsText(_en, room(StayGuests.women, const [])), 'Women only');
    expect(stayGuestsText(_en, room(StayGuests.men, const [])), 'Men only');
    expect(stayGuestsText(_en, room(StayGuests.anyone, const [])), 'Women and men');
    expect(stayGuestsText(_en, room(null, const [])), isNull);
    expect(stayGuestsText(_en, const CardRental(state: RentalState.available)), isNull);
    expect(rentalAsksText(_en, room(null, const [])), 'At least 1 month');
    expect(rentalAsksText(_en, room(null, [StayInclusion.ac])), 'AC · At least 1 month');
    expect(
      rentalAsksText(_en, room(null, StayInclusion.values)),
      'Food, Wi-Fi, AC, attached bathroom, laundry and housekeeping · At least 1 month',
    );
    expect(rentalAsksText(_kn, room(null, StayInclusion.values)), startsWith('ಊಟ, ವೈ-ಫೈ'));
  });
}
