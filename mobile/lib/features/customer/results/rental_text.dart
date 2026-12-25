import 'package:intl/intl.dart';

import '../../../core/search/card_rental.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/hours_text.dart';

// A rental's words on a card (ST-112), as the web's rental-text.ts.

/// "Available now", "Available from 28 Dec". A page kept from earlier ([isKept]) can't say whether
/// it can be had now: "available" ends with the API's window, and a date may have passed (INV-06).
String rentalStateText(
  AppLocalizations strings,
  CardRental rental, {
  required DateTime now,
  required bool isKept,
}) {
  final day = rental.availableFrom == null
      ? ''
      : _dayText(strings.localeName, rental.availableFrom!, now);
  return switch (isKept ? RentalState.notConfirmed : rental.state) {
    RentalState.available => strings.cardRentalAvailable,
    RentalState.fromDate => strings.cardRentalFromDate(day),
    RentalState.unavailable => strings.cardRentalUnavailable,
    RentalState.dueBack => strings.cardRentalDueBack(day),
    RentalState.notConfirmed => strings.cardRentalNotConfirmed,
  };
}

/// "28 Dec", with the year when it isn't this one in India.
String _dayText(String localeName, String date, DateTime now) {
  final day = DateTime.parse(date);
  return day.year == inIndia(now).year
      ? dateText(localeName, date)
      : DateFormat('d MMM y', localeName).format(day);
}

/// "At least 1 day · Bring a driving licence and ID proof"; null when its shop asks for neither.
String? rentalAsksText(AppLocalizations strings, CardRental rental) {
  final shortest = rental.shortest;
  final asks = [
    if (shortest != null) strings.cardRentalAtLeast(_timeText(strings, shortest)),
    if (rental.papers.isNotEmpty) strings.cardRentalBring(_papersText(strings, rental.papers)),
  ];
  return asks.isEmpty ? null : asks.join(' · ');
}

String _timeText(AppLocalizations strings, ({int count, RentalPeriod period}) time) =>
    switch (time.period) {
      RentalPeriod.hour => strings.rentalHours(time.count),
      RentalPeriod.day => strings.rentalDays(time.count),
      RentalPeriod.week => strings.rentalWeeks(time.count),
      RentalPeriod.month => strings.rentalMonths(time.count),
    };

/// "a driving licence, ID proof and address proof".
String _papersText(AppLocalizations strings, List<RentalPaper> papers) {
  final names = [
    for (final paper in papers)
      switch (paper) {
        RentalPaper.drivingLicence => strings.rentalDrivingLicence,
        RentalPaper.idProof => strings.rentalIdProof,
        RentalPaper.addressProof => strings.rentalAddressProof,
      },
  ];
  if (names.length == 1) return names.single;
  return strings.listAnd(names.take(names.length - 1).join(', '), names.last);
}
