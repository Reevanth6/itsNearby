import 'dart:math' as math;

import 'package:intl/intl.dart';

import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';

// What a result card says, as text (01 §3.3, 02 §1.1), as the web's result-text.ts: each part
// once, for the card and for its accessible name.

const _metresPerKm = 1000;
const _minApproximateKm = 0.1;

// "1,50,000" in both languages, as the web: Indian grouping, at most two decimals.
final _rupees = NumberFormat('#,##,##0.##', 'en_IN');

String rupees(num amountInr) => _rupees.format(amountInr);

/// UX-DS-16: "850 m" under a kilometre (to 10 m), else "1.2 km".
String distanceText(AppLocalizations strings, num distanceKm) {
  final metres = (distanceKm * 100).round() * 10;
  if (metres < _metresPerKm) return strings.resultsMetres(metres);
  return strings.resultsKm(_oneDecimal(distanceKm));
}

/// What a card shows of where a provider is, and what TalkBack says of it.
typedef PlaceText = ({String shown, String spoken});

/// ST-051 UX §12/§19: "~2.4 km" to a point found from an address, always in kilometres to one
/// decimal and never under 0.1, since the point may be a locality's centre. TalkBack would read
/// "~" as "tilde", so it says "About 2.4 km".
PlaceText approximateDistanceText(AppLocalizations strings, num distanceKm) {
  final km = _oneDecimal(math.max(_minApproximateKm, distanceKm));
  return (shown: strings.resultsKmApprox(km), spoken: strings.resultsKmApproxSpoken(km));
}

/// A distance, or "Serves your area" (LOC-05.1); null when neither is known. A PG that shows no
/// address doesn't serve an area, people live there: it says to call for it (ST-114, DEC-091).
PlaceText? placeText(AppLocalizations strings, ResultCard card) {
  final distanceKm = card.distanceKm;
  if (distanceKm != null) {
    if (card.isLocationApproximate) return approximateDistanceText(strings, distanceKm);
    return _sayAsShown(distanceText(strings, distanceKm));
  }
  if (!card.coversYourArea) return null;
  return _sayAsShown(card.isStay ? strings.stayCallForAddress : strings.cardServesYourArea);
}

PlaceText _sayAsShown(String text) => (shown: text, spoken: text);

/// 01 §5.2: "from", "per hour" and the unit ("₹400 / day", 08 G-1) are said, and a quote never
/// shows a number.
String priceText(AppLocalizations strings, CardPrice price) => switch (price.type) {
  PriceType.quote => strings.cardPriceQuote,
  PriceType.fixed => _perUnit(strings, strings.cardPrice(rupees(price.amountInr!)), price.unit),
  PriceType.startingAt => _perUnit(
    strings,
    strings.cardPriceStartingAt(rupees(price.amountInr!)),
    price.unit,
  ),
  PriceType.hourly => strings.cardPriceHourly(rupees(price.amountInr!)),
};

String _perUnit(AppLocalizations strings, String price, String? unit) =>
    unit == null ? price : strings.cardPricePerUnit(price, unit);

/// 01 §3.3: stale stock is never shown as in stock; an unknown status says nothing.
String? stockText(AppLocalizations strings, CardStock stock) {
  return switch (stock.status) {
    StockStatus.unknown => null,
    _ when stock.freshness == Freshness.stale => strings.cardStockStale,
    StockStatus.inStock => strings.cardStockInStock,
    StockStatus.lowStock => strings.cardStockLowStock,
    StockStatus.outOfStock => strings.cardStockOutOfStock,
    StockStatus.onOrder => strings.cardStockOnOrder,
  };
}

/// "Confirmed 2 days ago", or "Not recently confirmed" once the API says it is stale (UX-DS-03:
/// the app never works freshness out itself); null when there is nothing to say. Whole days from
/// one day on, else whole hours; a time in the future is "just now".
String? confirmedText(
  AppLocalizations strings, {
  required String? confirmedAt,
  required Freshness freshness,
  required DateTime now,
}) {
  if (freshness == Freshness.stale) return strings.trustNotRecentlyConfirmed;
  final at = confirmedAt == null ? null : DateTime.tryParse(confirmedAt);
  if (at == null) return null;
  final age = now.difference(at);
  if (age.inDays >= 1) return strings.cardConfirmedDaysAgo(age.inDays);
  if (age.inHours >= 1) return strings.cardConfirmedHoursAgo(age.inHours);
  return strings.cardConfirmedNow;
}

/// 02 §1.1's labels, as text: colour is never the only sign (UX-DS-01). Nothing here depends on
/// a plan or payment (SRCH-04.1).
List<String> trustLabels(AppLocalizations strings, ResultCard card) {
  final isFresh =
      card.price?.freshness == Freshness.fresh || card.stock?.freshness == Freshness.fresh;
  return [
    if (card.kind == ResultKind.potentialSeller) strings.trustMaySell,
    // About stock and price; a rental says itself whether it can be had (DEC-088).
    if (card.kind == ResultKind.exactOffer && isFresh && card.rental == null)
      strings.trustProviderConfirmed,
    if (card.isVerifiedProvider) strings.trustVerifiedProvider,
    if (!card.isManaged) strings.trustUnmanaged,
  ];
}

/// "1.2", or "3" for a whole number, as the web shows a kilometre figure.
String _oneDecimal(num value) {
  final rounded = (value * 10).round() / 10;
  return rounded == rounded.roundToDouble() ? '${rounded.round()}' : '$rounded';
}
