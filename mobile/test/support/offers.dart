import 'branch_profile.dart';

// The public offer answers for tests (ST-066 s3), as API-21.1 to 21.3 and the taxonomy send them.

const offerId = '01938a1e-0000-7000-8000-0000000000f1';
const categoryId = '01938a1e-0000-7000-8000-0000000000c1';

/// A card of a business's offers: a fixed price and stock, confirmed lately, with [changes] over
/// the top level.
Map<String, Object?> offerCard(
  int number, {
  String? title,
  Map<String, Object?> changes = const {},
}) => {
  'id': number == 1 ? offerId : '01938a1e-0000-7000-8000-${'f$number'.padLeft(12, '0')}',
  'slug': 'offer-$number',
  'title': title ?? 'Offer $number',
  'categoryId': categoryId,
  'price': fixedPrice(1499),
  'stock': {'status': 'IN_STOCK', 'confirmedAt': '2026-12-13T07:00:00Z', 'freshness': 'FRESH'},
  'images': <Object>[],
  ...changes,
};

Map<String, Object?> fixedPrice(num amount, {Map<String, Object?> changes = const {}}) => {
  'type': 'FIXED',
  'amount': amount,
  'currency': 'INR',
  'confirmedAt': '2026-12-13T07:00:00Z',
  'freshness': 'FRESH',
  ...changes,
};

/// API-21.3's answer for the product of the owner's drawing.
Map<String, Object?> offerDetailAnswer({Map<String, Object?> changes = const {}}) => {
  ...offerCard(1, title: 'Samsung 25W Super Fast Charger'),
  'slug': 'samsung-25w-super-fast-charger',
  'brand': 'Samsung',
  'model': 'EP-TA800',
  'price': fixedPrice(1499, changes: {'mrp': 1999}),
  'validUntil': '2027-03-31T18:29:59Z',
  'description': 'Fast charger with a USB-C socket. Cable not included.',
  'attributes': {'socket': 'USB_C', 'power': 25, 'is_original': true},
  'batches': <Object>[],
  'branch': {
    'id': branchId,
    'name': 'Sri Ganesh Electricals',
    'slug': 'sri-ganesh-electricals-koramangala',
    'locationType': 'STOREFRONT',
    'localityName': 'Koramangala',
    'isVerifiedProvider': true,
  },
  ...changes,
};

/// A category's labels, for [offerDetailAnswer]'s attributes.
Map<String, Object?> categoryAnswer({Map<String, Object?> changes = const {}}) => {
  'id': categoryId,
  'name': 'Chargers and cables',
  'kind': 'PRODUCT',
  'attributes': [
    {
      'key': 'socket',
      'label': 'Socket',
      'dataType': 'ENUM',
      'unit': null,
      'enumOptions': [
        {'value': 'USB_C', 'label': 'USB-C'},
        {'value': 'MICRO', 'label': null},
      ],
    },
    {'key': 'power', 'label': 'Power', 'dataType': 'UNIT_NUMBER', 'unit': 'W'},
    {'key': 'is_original', 'label': 'Original', 'dataType': 'BOOLEAN', 'unit': null},
  ],
  ...changes,
};
