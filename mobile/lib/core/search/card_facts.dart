import '../shape.dart';
import 'search_values.dart';

// An offer's price and stock, as the API sends them on a search card, in a business's list and on
// the offer's own page (03 §4.7, API-21.1 to 21.3): one reader, so that no screen shows what
// another refuses.

/// A price by its type: [amountInr] is null only for a quote, which never shows a figure.
class CardPrice {
  const CardPrice({
    required this.type,
    required this.amountInr,
    required this.confirmedAt,
    required this.freshness,
    this.maxAmountInr,
    this.unit,
    this.minHours,
  });

  final PriceType type;
  final num? amountInr;

  /// The upper end of a starting price.
  final num? maxAmountInr;

  /// What it is for, in the provider's words: "day", "kg". Null for a single price.
  final String? unit;

  /// The fewest hours of an hourly price.
  final int? minHours;
  final String? confirmedAt;
  final Freshness freshness;
}

class CardStock {
  const CardStock({required this.status, required this.confirmedAt, required this.freshness});

  final StockStatus status;
  final String? confirmedAt;
  final Freshness freshness;
}

/// The price of an answer, or null for another shape: a price without a figure can't be shown, but
/// for a quote (01 §5.2), which keeps none whatever came with it (CAT-02.1).
CardPrice? cardPriceOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  final type = byApiName(PriceType.values, value['type']);
  final freshness = byApiName(Freshness.values, value['freshness']);
  if (type == null || freshness == null || !isOptional(value['confirmedAt'], isText)) return null;
  final confirmedAt = textOrNull(value['confirmedAt']);
  if (type == PriceType.quote) {
    return CardPrice(type: type, amountInr: null, confirmedAt: confirmedAt, freshness: freshness);
  }
  final maxAmount = value['maxAmount'];
  final minHours = value['minHours'];
  if (!isNonNegative(value['amount'])) return null;
  return CardPrice(
    type: type,
    amountInr: value['amount'] as num,
    maxAmountInr: isNonNegative(maxAmount) ? maxAmount as num : null,
    unit: textOrNull(value['unit']),
    minHours: minHours is int && minHours > 0 ? minHours : null,
    confirmedAt: confirmedAt,
    freshness: freshness,
  );
}

/// The stock of an answer, or null for another shape.
CardStock? cardStockOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  final status = byApiName(StockStatus.values, value['status']);
  final freshness = byApiName(Freshness.values, value['freshness']);
  if (status == null || freshness == null || !isOptional(value['confirmedAt'], isText)) return null;
  return CardStock(
    status: status,
    confirmedAt: textOrNull(value['confirmedAt']),
    freshness: freshness,
  );
}
