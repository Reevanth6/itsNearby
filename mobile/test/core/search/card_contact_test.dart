import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/card_contact.dart';
import 'package:itsnearby/core/search/search_page.dart';

/// What a result card offers to reach its branch (design ST-043 §4, ADR-12, DEC-033, DEC-034,
/// LOC-05.1; security review S-4), as the web's `cardContactOf`.
void main() {
  Map<String, dynamic> card(Map<String, dynamic> changes) => {
    'resultKind': 'EXACT_OFFER',
    'locationType': 'STOREFRONT',
    ...changes,
  };
  const signedIn = {'contactAccess': 'AVAILABLE', 'primaryPhone': '+919845012345'};

  test("gives a signed-in user the card's phone, and Directions where the API allows them", () {
    final withDirections = cardContactOf(card({...signedIn, 'directionsAvailable': true}))!;
    final without = cardContactOf(card({...signedIn, 'directionsAvailable': false}))!;

    expect(withDirections.isSignInRequired, isFalse);
    expect(withDirections.callNumber, '+919845012345');
    expect(withDirections.hasDirections, isTrue);
    expect(without.hasDirections, isFalse);
  });

  test('calls only an E.164 phone (S-4)', () {
    for (final phone in ['javascript:alert(1)', '+91984501234', 919845012345, null]) {
      expect(cardContactOf(card({...signedIn, 'primaryPhone': phone}))!.callNumber, isNull);
    }
  });

  test('gives a guest sign-in, with Directions only for a place with a door (LOC-05.1)', () {
    const guest = {'contactAccess': 'SIGN_IN_REQUIRED'};
    final storefront = cardContactOf(card(guest))!;
    final serviceArea = cardContactOf(
      card({...guest, 'resultKind': 'PROVIDER', 'locationType': 'SERVICE_AREA_ONLY'}),
    )!;

    expect(storefront.isSignInRequired, isTrue);
    expect(storefront.hasDirections, isTrue);
    expect(storefront.callNumber, isNull);
    expect(serviceArea.hasDirections, isFalse);
  });

  test('never gives a service area Directions, even if the API says so (LOC-05.1)', () {
    final contact = cardContactOf(
      card({...signedIn, 'locationType': 'SERVICE_AREA_ONLY', 'directionsAvailable': true}),
    )!;

    expect(contact.hasDirections, isFalse);
  });

  test('offers nothing for a potential seller, a closed business or an unknown access', () {
    expect(cardContactOf(card({...signedIn, 'resultKind': 'POTENTIAL_SELLER'})), isNull);
    expect(cardContactOf(card({...signedIn, 'operationalStatus': 'PERMANENTLY_CLOSED'})), isNull);
    expect(
      cardContactOf(card({...signedIn, 'operationalStatus': 'TEMPORARILY_CLOSED'})),
      isNotNull,
    );
    expect(cardContactOf(card({'contactAccess': 'LICENSED'})), isNull);
    expect(cardContactOf(card({})), isNull);
  });

  test('a card read from the answer carries its offer', () {
    final page = searchPageOf({
      'query': <String, Object?>{},
      'location': {'radiusKm': 5},
      'results': [
        card({
          ...signedIn,
          'offerId': 'offer-1',
          'title': 'Bulb',
          'branchId': 'branch-1',
          'categories': <Object>[],
          'isVerifiedProvider': false,
          'managementStatus': 'MANAGED',
        }),
      ],
      'nextCursor': null,
      'notices': <Object>[],
    })!;

    expect(page.cards.single.contact?.callNumber, '+919845012345');
  });
}
