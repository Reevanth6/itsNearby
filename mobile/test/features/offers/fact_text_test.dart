import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/core/offers/public_offer.dart';
import 'package:itsnearby/core/search/search_values.dart';
import 'package:itsnearby/features/customer/offers/fact_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

// An offer's price and stock in words (ST-066 design §3; 01 §3.3, §5.2, §5.4), the same on a search
// card, in a list and on the offer's page.

final _en = lookupAppLocalizations(const Locale('en'));
final _kn = lookupAppLocalizations(const Locale('kn'));
final _now = DateTime.utc(2026, 12, 7, 10);

CardPrice _price(
  PriceType type, {
  num? amount,
  num? max,
  String? unit,
  int? minHours,
  String? confirmedAt,
  Freshness freshness = Freshness.fresh,
}) => CardPrice(
  type: type,
  amountInr: amount,
  maxAmountInr: max,
  unit: unit,
  minHours: minHours,
  confirmedAt: confirmedAt,
  freshness: freshness,
);

CardStock _stock(
  StockStatus status, {
  Freshness freshness = Freshness.fresh,
  String? confirmedAt,
}) => CardStock(status: status, confirmedAt: confirmedAt, freshness: freshness);

void main() {
  setUpAll(initializeDateFormatting);

  test('prices say "from", "per hour", the range and the unit; a quote has no number '
      '(01 §5.2)', () {
    expect(priceText(_en, _price(PriceType.fixed, amount: 1250000)), '₹12,50,000');
    expect(priceText(_en, _price(PriceType.startingAt, amount: 499.5)), 'Starting at ₹499.5');
    expect(priceText(_en, _price(PriceType.startingAt, amount: 199, max: 499)), '₹199–₹499');
    expect(priceText(_en, _price(PriceType.hourly, amount: 300)), '₹300/hour');
    expect(priceText(_en, _price(PriceType.quote)), 'Price on enquiry');
    expect(priceText(_en, _price(PriceType.fixed, amount: 400, unit: 'day')), '₹400 / day');
    expect(
      priceText(_en, _price(PriceType.startingAt, amount: 650, max: 900, unit: 'month')),
      '₹650–₹900 / month',
    );
    // An hourly price has its unit in its words already.
    expect(priceText(_en, _price(PriceType.hourly, amount: 300, unit: 'visit')), '₹300/hour');
    expect(priceText(_kn, _price(PriceType.startingAt, amount: 1000)), '₹1,000 ರಿಂದ ಆರಂಭ');
  });

  test('notes: the fewest hours of an hourly price, and a product’s MRP', () {
    final hourly = _price(PriceType.hourly, amount: 300, minHours: 2);
    expect(priceNotes(_en, hourly), ['Minimum 2 hours']);
    expect(priceNotes(_en, _price(PriceType.hourly, amount: 300, minHours: 1)), ['Minimum 1 hour']);
    expect(priceNotes(_en, _price(PriceType.fixed, amount: 300, minHours: 2)), isEmpty);
    expect(priceNotes(_en, _price(PriceType.fixed, amount: 1499), mrpInr: 1999), ['MRP ₹1,999']);
  });

  test(
    'how sure a price is: current, ageing, stale with and without a date (AC-3, AC-5, AC-6)',
    () {
      String? sure(Freshness freshness, String? at) => priceConfirmedText(
        _en,
        _price(PriceType.fixed, amount: 1, confirmedAt: at, freshness: freshness),
        _now,
      );
      expect(sure(Freshness.fresh, '2026-12-05T09:00:00Z'), 'Confirmed 2 days ago');
      expect(
        sure(Freshness.aging, '2026-11-28T09:00:00Z'),
        'Confirmed 9 days ago – may have changed',
      );
      // 20:00 UTC on 31 Aug is already 1 September in India.
      expect(sure(Freshness.stale, '2026-08-31T20:00:00Z'), 'Last confirmed price (1 Sep 2026)');
      expect(sure(Freshness.stale, null), 'Not recently confirmed');
      expect(sure(Freshness.stale, 'last week'), 'Not recently confirmed');
      expect(sure(Freshness.fresh, null), isNull);
      expect(
        priceConfirmedText(
          _en,
          _price(PriceType.quote, freshness: Freshness.stale, confirmedAt: '2026-09-01T07:00:00Z'),
          _now,
        ),
        isNull,
        reason: 'there is no price to be sure of (AC-4)',
      );
    },
  );

  test('stock: each status, stale never as in stock, unknown says nothing (01 §3.3)', () {
    expect(stockText(_en, _stock(StockStatus.inStock)), 'In stock');
    expect(stockText(_en, _stock(StockStatus.lowStock)), 'Low stock');
    expect(stockText(_en, _stock(StockStatus.outOfStock)), 'Out of stock');
    expect(stockText(_en, _stock(StockStatus.onOrder)), 'More stock on the way');
    final stale = _stock(StockStatus.inStock, freshness: Freshness.stale);
    expect(stockText(_en, stale), 'Stock not recently confirmed');
    expect(stockText(_en, _stock(StockStatus.unknown)), isNull);
    expect(stockText(_en, _stock(StockStatus.unknown, freshness: Freshness.stale)), isNull);
  });

  test('a stock’s label has its own confirmation and colour; a stale one has neither', () {
    const at = '2026-12-05T09:00:00Z';
    ({String text, LabelTone tone})? label(StockStatus status, [Freshness? freshness]) =>
        stockLabel(
          _en,
          _stock(status, confirmedAt: at, freshness: freshness ?? Freshness.fresh),
          _now,
        );
    expect(label(StockStatus.inStock), (
      text: 'In stock · Confirmed 2 days ago',
      tone: LabelTone.good,
    ));
    expect(label(StockStatus.outOfStock)?.tone, LabelTone.bad);
    expect(label(StockStatus.lowStock)?.tone, LabelTone.careful);
    expect(label(StockStatus.onOrder)?.tone, LabelTone.careful);
    expect(
      label(StockStatus.inStock, Freshness.aging)?.text,
      'In stock · Confirmed 2 days ago – may have changed',
    );
    expect(label(StockStatus.inStock, Freshness.stale), (
      text: 'Stock not recently confirmed',
      tone: LabelTone.plain,
    ));
    expect(label(StockStatus.unknown), isNull);
    expect(stockLabel(_en, _stock(StockStatus.inStock), _now)?.text, 'In stock');
  });

  test('when it was confirmed: days, hours, just now; unknown says nothing (UX-DS-03)', () {
    String? confirmed(String? at) => confirmedAgoText(_en, at, _now);

    expect(confirmed('2026-12-05T09:00:00Z'), 'Confirmed 2 days ago');
    expect(confirmed('2026-12-06T09:00:00Z'), 'Confirmed 1 day ago');
    expect(confirmed('2026-12-07T07:30:00Z'), 'Confirmed 2 hours ago');
    expect(confirmed('2026-12-07T08:59:00Z'), 'Confirmed 1 hour ago');
    expect(confirmed('2026-12-07T09:30:00Z'), 'Confirmed just now');
    // A clock behind the server's: never "in 2 hours".
    expect(confirmed('2026-12-07T12:00:00Z'), 'Confirmed just now');
    expect(confirmed(null), isNull);
    expect(confirmed('yesterday'), isNull);
  });

  test('rupees group the Indian way', () {
    expect(rupees(150000), '1,50,000');
    expect(rupees(99.999), '100');
  });
}
