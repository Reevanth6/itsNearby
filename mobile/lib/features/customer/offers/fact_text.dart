import 'package:intl/intl.dart';

import '../../../core/look/state_label.dart';
import '../../../core/offers/public_offer.dart';
import '../../../core/search/search_values.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/hours_text.dart';

// An offer's price and stock in words, each with how sure it is (ST-066 design §3; 01 §3.3, §5.2,
// §5.4; UX-DS-04): the same on a search card, in a business's list and on the offer's page, and the
// same as the web's.

// "1,50,000" in both languages, as the web: Indian grouping, at most two decimals.
final _rupees = NumberFormat('#,##,##0.##', 'en_IN');

String rupees(num amountInr) => _rupees.format(amountInr);

/// Only an amount: "10000", "₹ 10000", or grouped, "1,50,000". "1,0,0,0" is left as typed, and so
/// is one of more than 12 digits: past 19 it isn't a whole number any more (BUG-074). The web's
/// `BARE_AMOUNT` (rental-text.ts) is the same.
final _bareAmount = RegExp(r'^₹?\s*(\d{1,9}|\d{1,3}(?:,\d{2}){0,3},\d{3}|\d{1,3}(?:,\d{3}){1,3})$');

/// A deposit is the provider's own text ("One month's rent"). One that is only an amount is written
/// as every other price is, "₹10,000" (BUG-059), as on the web.
String depositText(String deposit) {
  final amount = _bareAmount.firstMatch(deposit.trim())?.group(1);
  return amount == null ? deposit : '₹${rupees(int.parse(amount.replaceAll(',', '')))}';
}

/// 01 §5.2: "from", "per hour" and the unit ("₹400 / day", 08 G-1) are said, and a quote never
/// shows a number.
String priceText(AppLocalizations strings, CardPrice price) {
  final amount = price.amountInr;
  if (amount == null) return strings.cardPriceQuote;
  final maxAmount = price.maxAmountInr;
  final figure = switch (price.type) {
    PriceType.hourly => strings.cardPriceHourly(rupees(amount)),
    PriceType.startingAt when maxAmount != null => strings.cardPriceRange(
      rupees(amount),
      rupees(maxAmount),
    ),
    PriceType.startingAt => strings.cardPriceStartingAt(rupees(amount)),
    _ => strings.cardPrice(rupees(amount)),
  };
  final unit = price.type == PriceType.hourly ? null : price.unit;
  return unit == null ? figure : strings.cardPricePerUnit(figure, unit);
}

/// "Minimum 2 hours" and "MRP ₹1,999", where there are any.
List<String> priceNotes(AppLocalizations strings, CardPrice price, {num? mrpInr}) => [
  if (price.type == PriceType.hourly && price.minHours != null)
    strings.cardMinHours(price.minHours!),
  if (mrpInr != null) strings.cardMrp(rupees(mrpInr)),
];

/// How sure the price is, by the freshness the API sends: the app never works it out itself
/// (UX-DS-03). "Confirmed 2 days ago", with "may have changed" while it ages; once stale "Last
/// confirmed price ({date})", or "Not recently confirmed" when no confirmation counts. A quote says
/// nothing: there is no price to be sure of.
String? priceConfirmedText(AppLocalizations strings, CardPrice price, DateTime now) {
  if (price.type == PriceType.quote) return null;
  if (price.freshness != Freshness.stale) {
    return confirmedText(strings, price.confirmedAt, price.freshness, now);
  }
  final at = _momentOf(price.confirmedAt);
  return at == null
      ? strings.trustNotRecentlyConfirmed
      : strings.trustLastConfirmedPrice(fullDateText(strings.localeName, at));
}

/// 01 §3.3: stale stock is never shown as in stock; an unknown status says nothing.
String? stockText(AppLocalizations strings, CardStock stock) => switch (stock.status) {
  StockStatus.unknown => null,
  _ when stock.freshness == Freshness.stale => strings.cardStockStale,
  StockStatus.inStock => strings.cardStockInStock,
  StockStatus.lowStock => strings.cardStockLowStock,
  StockStatus.outOfStock => strings.cardStockOutOfStock,
  StockStatus.onOrder => strings.cardStockOnOrder,
};

/// "In stock · Confirmed 2 days ago" on its colour; stale stock says so itself, with no colour.
({String text, LabelTone tone})? stockLabel(
  AppLocalizations strings,
  CardStock stock,
  DateTime now,
) {
  final text = stockText(strings, stock);
  if (text == null) return null;
  if (stock.freshness == Freshness.stale) return (text: text, tone: LabelTone.plain);
  final confirmed = confirmedText(strings, stock.confirmedAt, stock.freshness, now);
  return (
    text: [text, ?confirmed].join(' · '),
    tone: switch (stock.status) {
      StockStatus.inStock => LabelTone.good,
      StockStatus.outOfStock => LabelTone.bad,
      _ => LabelTone.careful,
    },
  );
}

/// "Confirmed 2 days ago": whole days from one day on, else whole hours; a time in the future is
/// "just now". Null when it can't be told.
String? confirmedAgoText(AppLocalizations strings, String? confirmedAt, DateTime now) {
  final at = _momentOf(confirmedAt);
  if (at == null) return null;
  final age = now.difference(at);
  if (age.inDays >= 1) return strings.cardConfirmedDaysAgo(age.inDays);
  if (age.inHours >= 1) return strings.cardConfirmedHoursAgo(age.inHours);
  return strings.cardConfirmedNow;
}

/// "14 Dec 2026", the day in India.
String fullDateText(String localeName, DateTime moment) =>
    DateFormat('d MMM y', localeName).format(inIndia(moment));

/// "Confirmed 9 days ago", with "may have changed" while it ages (01 §5.4).
String? confirmedText(
  AppLocalizations strings,
  String? confirmedAt,
  Freshness freshness,
  DateTime now,
) {
  final confirmed = confirmedAgoText(strings, confirmedAt, now);
  return confirmed != null && freshness == Freshness.aging
      ? strings.cardMayHaveChanged(confirmed)
      : confirmed;
}

DateTime? _momentOf(String? moment) => moment == null ? null : DateTime.tryParse(moment);
