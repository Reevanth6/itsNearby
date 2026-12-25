import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_page.dart';
import 'package:itsnearby/features/customer/results/result_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

// What a result card says (01 §3.3, 02 §1.1, UX-DS-03, UX-DS-16), as the web's result-text.ts.

final _en = lookupAppLocalizations(const Locale('en'));
final _kn = lookupAppLocalizations(const Locale('kn'));
final _now = DateTime.utc(2026, 12, 7, 10);

ResultCard _card({
  ResultKind kind = ResultKind.exactOffer,
  num? distanceKm,
  bool isLocationApproximate = false,
  bool coversYourArea = false,
  CardPrice? price,
  CardStock? stock,
  bool isVerifiedProvider = false,
  bool isManaged = true,
  CardRental? rental,
}) => ResultCard(
  key: 'k',
  kind: kind,
  title: 't',
  branchId: 'b',
  categories: const [],
  isVerifiedProvider: isVerifiedProvider,
  isManaged: isManaged,
  distanceKm: distanceKm,
  isLocationApproximate: isLocationApproximate,
  coversYourArea: coversYourArea,
  price: price,
  stock: stock,
  rental: rental,
);

CardPrice _price(
  PriceType type, {
  num? amount,
  Freshness freshness = Freshness.fresh,
  String? unit,
}) => CardPrice(type: type, amountInr: amount, confirmedAt: null, freshness: freshness, unit: unit);

CardStock _stock(StockStatus status, {Freshness freshness = Freshness.fresh}) =>
    CardStock(status: status, confirmedAt: null, freshness: freshness);

void main() {
  test(
    'distances: metres to 10 m under a kilometre, else kilometres to one decimal (UX-DS-16)',
    () {
      expect(distanceText(_en, 0.843), '840 m');
      expect(distanceText(_en, 0.996), '1 km');
      expect(distanceText(_en, 1.25), '1.3 km');
      expect(distanceText(_en, 3), '3 km');
      expect(distanceText(_kn, 12.04), '12 ಕಿ.ಮೀ');
      expect(distanceText(_kn, 0.5), '500 ಮೀ');
    },
  );

  test('where: a distance, "Serves your area", or nothing (LOC-05.1)', () {
    expect(placeText(_en, _card(distanceKm: 2)), (shown: '2 km', spoken: '2 km'));
    expect(placeText(_en, _card(coversYourArea: true)), (
      shown: 'Serves your area',
      spoken: 'Serves your area',
    ));
    expect(placeText(_en, _card()), isNull);
  });

  test('a distance to a point found from an address is "~", in kilometres, said "About" '
      '(01 §4.4, ST-051 UX §12/§19)', () {
    expect(placeText(_en, _card(distanceKm: 2.43, isLocationApproximate: true)), (
      shown: '~2.4 km',
      spoken: 'About 2.4 km',
    ));
    expect(approximateDistanceText(_en, 0.83), (shown: '~0.8 km', spoken: 'About 0.8 km'));
    expect(approximateDistanceText(_en, 0.02), (shown: '~0.1 km', spoken: 'About 0.1 km'));
    expect(approximateDistanceText(_en, 12), (shown: '~12 km', spoken: 'About 12 km'));
    expect(approximateDistanceText(_kn, 2.43), (shown: '~2.4 ಕಿ.ಮೀ', spoken: 'ಸುಮಾರು 2.4 ಕಿ.ಮೀ'));
  });

  test('prices say "from" and "per hour", and a quote has no number (01 §5.2)', () {
    expect(priceText(_en, _price(PriceType.fixed, amount: 1250000)), '₹12,50,000');
    expect(priceText(_en, _price(PriceType.startingAt, amount: 499.5)), 'Starting at ₹499.5');
    expect(priceText(_en, _price(PriceType.hourly, amount: 300)), '₹300/hour');
    expect(priceText(_en, _price(PriceType.quote)), 'Price on enquiry');
    // ST-112: "₹400" for a scooter would read as its price, not a day's rent (08 G-1).
    expect(priceText(_en, _price(PriceType.fixed, amount: 400, unit: 'day')), '₹400 / day');
    expect(
      priceText(_en, _price(PriceType.startingAt, amount: 650, unit: 'month')),
      'Starting at ₹650 / month',
    );
    expect(priceText(_kn, _price(PriceType.startingAt, amount: 1000)), '₹1,000 ರಿಂದ ಆರಂಭ');
  });

  test('stock: each status, stale never as in stock, unknown says nothing (01 §3.3)', () {
    expect(stockText(_en, _stock(StockStatus.inStock)), 'In stock');
    expect(stockText(_en, _stock(StockStatus.lowStock)), 'Low stock');
    expect(stockText(_en, _stock(StockStatus.outOfStock)), 'Out of stock');
    expect(stockText(_en, _stock(StockStatus.onOrder)), 'More stock on the way');
    expect(
      stockText(_en, _stock(StockStatus.inStock, freshness: Freshness.stale)),
      'Stock not recently confirmed',
    );
    expect(stockText(_en, _stock(StockStatus.unknown)), isNull);
    expect(stockText(_en, _stock(StockStatus.unknown, freshness: Freshness.stale)), isNull);
  });

  test('when it was confirmed: days, hours, just now; stale says so; unknown says nothing '
      '(UX-DS-03)', () {
    String? confirmed(String? at, [Freshness freshness = Freshness.fresh]) =>
        confirmedText(_en, confirmedAt: at, freshness: freshness, now: _now);

    expect(confirmed('2026-12-05T09:00:00Z'), 'Confirmed 2 days ago');
    expect(confirmed('2026-12-06T09:00:00Z'), 'Confirmed 1 day ago');
    expect(confirmed('2026-12-07T07:30:00Z'), 'Confirmed 2 hours ago');
    expect(confirmed('2026-12-07T08:59:00Z'), 'Confirmed 1 hour ago');
    expect(confirmed('2026-12-07T09:30:00Z'), 'Confirmed just now');
    // A clock behind the server's: never "in 2 hours".
    expect(confirmed('2026-12-07T12:00:00Z'), 'Confirmed just now');
    expect(confirmed('2026-12-01T00:00:00Z', Freshness.stale), 'Not recently confirmed');
    expect(confirmed(null), isNull);
    expect(confirmed('yesterday'), isNull);
    expect(
      confirmedText(
        _kn,
        confirmedAt: '2026-12-05T09:00:00Z',
        freshness: Freshness.aging,
        now: _now,
      ),
      '2 ದಿನಗಳ ಹಿಂದೆ ದೃಢೀಕರಿಸಲಾಗಿದೆ',
    );
  });

  test('labels, as text: never colour alone, never a plan (UX-DS-01, SRCH-04.1)', () {
    expect(trustLabels(_en, _card(kind: ResultKind.potentialSeller, isManaged: false)), [
      'May sell – not confirmed',
      'Not managed by owner',
    ]);
    expect(
      trustLabels(_en, _card(price: _price(PriceType.fixed, amount: 1), isVerifiedProvider: true)),
      ['Provider confirmed', 'Verified business'],
    );
    expect(trustLabels(_en, _card(stock: _stock(StockStatus.inStock))), ['Provider confirmed']);
    // DEC-088: beside "Not available for now" it would say the opposite.
    expect(
      trustLabels(
        _en,
        _card(
          price: _price(PriceType.fixed, amount: 400),
          rental: const CardRental(state: RentalState.unavailable),
        ),
      ),
      isEmpty,
    );
    expect(
      trustLabels(
        _en,
        _card(price: _price(PriceType.fixed, amount: 1, freshness: Freshness.aging)),
      ),
      isEmpty,
    );
    // A fresh business has no offer to confirm.
    expect(
      trustLabels(_en, _card(kind: ResultKind.provider, stock: _stock(StockStatus.inStock))),
      isEmpty,
    );
  });

  test('rupees group the Indian way', () {
    expect(rupees(150000), '1,50,000');
    expect(rupees(99.999), '100');
  });
}
