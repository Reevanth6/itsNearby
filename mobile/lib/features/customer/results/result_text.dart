import 'package:intl/intl.dart';

import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';

// What a result card says, as text (01 §3.3, 02 §1.1), as the web's result-text.ts: each part
// once, for the card and for its accessible name.

const _metresPerKm = 1000;

// "1,50,000" in both languages, as the web: Indian grouping, at most two decimals.
final _rupees = NumberFormat('#,##,##0.##', 'en_IN');

String rupees(num amountInr) => _rupees.format(amountInr);

/// UX-DS-16: "850 m" under a kilometre (to 10 m), else "1.2 km".
String distanceText(AppLocalizations strings, num distanceKm) {
  final metres = (distanceKm * 100).round() * 10;
  if (metres < _metresPerKm) return strings.resultsMetres(metres);
  return strings.resultsKm(_oneDecimal(distanceKm));
}

/// A distance, or "Serves your area" (LOC-05.1); null when neither is known.
String? placeText(AppLocalizations strings, ResultCard card) {
  final distanceKm = card.distanceKm;
  if (distanceKm != null) return distanceText(strings, distanceKm);
  return card.coversYourArea ? strings.cardServesYourArea : null;
}

/// 01 §5.2: "from" and "per hour" are said, and a quote never shows a number.
String priceText(AppLocalizations strings, CardPrice price) => switch (price.type) {
  PriceType.quote => strings.cardPriceQuote,
  PriceType.fixed => strings.cardPrice(rupees(price.amountInr!)),
  PriceType.startingAt => strings.cardPriceStartingAt(rupees(price.amountInr!)),
  PriceType.hourly => strings.cardPriceHourly(rupees(price.amountInr!)),
};

/// 01 §3.3: stale stock is never shown as in stock; an unknown status says nothing.
String? stockText(AppLocalizations strings, CardStock stock) {
  if (stock.status == StockStatus.unknown) return null;
  if (stock.freshness == Freshness.stale) return strings.cardStockStale;
  return switch (stock.status) {
    StockStatus.inStock => strings.cardStockInStock,
    StockStatus.lowStock => strings.cardStockLowStock,
    StockStatus.outOfStock => strings.cardStockOutOfStock,
    StockStatus.onOrder || StockStatus.unknown => strings.cardStockOnOrder,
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
    if (card.kind == ResultKind.exactOffer && isFresh) strings.trustProviderConfirmed,
    if (card.isVerifiedProvider) strings.trustVerifiedProvider,
    if (!card.isManaged) strings.trustUnmanaged,
  ];
}

/// "1.2", or "3" for a whole number, as the web shows a kilometre figure.
String _oneDecimal(num value) {
  final rounded = (value * 10).round() / 10;
  return rounded == rounded.roundToDouble() ? '${rounded.round()}' : '$rounded';
}
