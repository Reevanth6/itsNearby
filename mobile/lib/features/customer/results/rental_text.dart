import 'package:intl/intl.dart';

import '../../../core/look/state_label.dart';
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

/// "Women only" (ST-114); null for anything but a PG's room.
String? stayGuestsText(AppLocalizations strings, CardRental rental) =>
    switch (rental.stay?.guests) {
      StayGuests.women => strings.stayWomen,
      StayGuests.men => strings.stayMen,
      StayGuests.anyone => strings.stayAnyone,
      null => null,
    };

/// "At least 1 day · Bring a driving licence and ID proof", after what a room's rent includes
/// (ST-114); null when there is nothing to say.
String? rentalAsksText(AppLocalizations strings, CardRental rental) {
  final shortest = rental.shortest;
  final included = rental.stay?.included ?? const [];
  final asks = [
    if (included.isNotEmpty) _includedText(strings, included),
    if (shortest != null) strings.cardRentalAtLeast(rentalTimeText(strings, shortest)),
    if (rental.papers.isNotEmpty) strings.cardRentalBring(_papersText(strings, rental.papers)),
  ];
  return asks.isEmpty ? null : asks.join(' · ');
}

/// "1 day", "2 weeks".
String rentalTimeText(AppLocalizations strings, ({int count, RentalPeriod period}) time) =>
    switch (time.period) {
      RentalPeriod.hour => strings.rentalHours(time.count),
      RentalPeriod.day => strings.rentalDays(time.count),
      RentalPeriod.week => strings.rentalWeeks(time.count),
      RentalPeriod.month => strings.rentalMonths(time.count),
    };

/// "a driving licence, ID proof and address proof".
String _papersText(AppLocalizations strings, List<RentalPaper> papers) => _listText(strings, [
  for (final paper in papers)
    switch (paper) {
      RentalPaper.drivingLicence => strings.rentalDrivingLicence,
      RentalPaper.idProof => strings.rentalIdProof,
      RentalPaper.addressProof => strings.rentalAddressProof,
    },
]);

/// "Food, Wi-Fi and attached bathroom".
String _includedText(AppLocalizations strings, List<StayInclusion> included) {
  return _capitalised(
    _listText(strings, [for (final inclusion in included) _inclusionText(strings, inclusion)]),
  );
}

/// "Food", as an item of a list.
String inclusionText(AppLocalizations strings, StayInclusion inclusion) =>
    _capitalised(_inclusionText(strings, inclusion));

String _inclusionText(AppLocalizations strings, StayInclusion inclusion) => switch (inclusion) {
  StayInclusion.food => strings.stayFood,
  StayInclusion.wifi => strings.stayWifi,
  StayInclusion.ac => strings.stayAc,
  StayInclusion.attachedBathroom => strings.stayAttachedBathroom,
  StayInclusion.laundry => strings.stayLaundry,
  StayInclusion.housekeeping => strings.stayHousekeeping,
};

String _capitalised(String text) => '${text[0].toUpperCase()}${text.substring(1)}';

/// The colour of a rental's state; the words always say it too (UX-DS-01).
LabelTone rentalTone(RentalState state) => switch (state) {
  RentalState.available => LabelTone.good,
  RentalState.fromDate => LabelTone.careful,
  _ => LabelTone.plain,
};

/// "A", "A and B", "A, B and C".
String _listText(AppLocalizations strings, List<String> names) {
  if (names.length == 1) return names.single;
  return strings.listAnd(names.take(names.length - 1).join(', '), names.last);
}
