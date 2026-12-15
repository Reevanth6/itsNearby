import 'dart:math';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/contact_links.dart';
import 'package:itsnearby/core/profile/public_branch.dart';
import 'package:itsnearby/core/profile/public_branch_reader.dart';
import 'package:itsnearby/core/random_id.dart';

import '../../support/branch_profile.dart';

PublicBranch branchWith(Map<String, Object?> changes) =>
    publicBranchOf(branchAnswer(changes: changes));

Map<String, Object?> contact(String kind, String value, {bool isPrimary = false}) => {
  'kind': kind,
  'value': value,
  'isPrimary': isPrimary,
};

/// What Call, WhatsApp and Directions open (design ST-043 §4, ADR-12, ADR-13.3), built only from
/// well-formed values (security review ST-043 S-4).
void main() {
  group('the number to call', () {
    test('is the primary phone, else the first one', () {
      final primaryLast = branchWith({
        ...signedInChanges,
        'contacts': [
          contact('PHONE', '+918041234567'),
          contact('PHONE', '+919845012345', isPrimary: true),
        ],
      });
      final nonePrimary = branchWith({
        ...signedInChanges,
        'contacts': [contact('PHONE', '+918041234567'), contact('PHONE', '+919845012345')],
      });

      expect(callNumberOf(primaryLast), '+919845012345');
      expect(callNumberOf(nonePrimary), '+918041234567');
    });

    test('is never a number of another form, even the primary one (S-4)', () {
      final branch = branchWith({
        ...signedInChanges,
        'contacts': [
          contact('PHONE', 'tel:+919845012345', isPrimary: true),
          contact('PHONE', '+91984501234'),
          contact('PHONE', '+9198450123456'),
          contact('PHONE', '+449845012345'),
          contact('WHATSAPP', '+919845012345'),
        ],
      });

      expect(callNumberOf(branch), isNull);
      expect(callNumberOf(branchWith(const {})), isNull);
    });
  });

  test("WhatsApp takes the first well-formed WHATSAPP number, and only that kind", () {
    final branch = branchWith({
      ...signedInChanges,
      'contacts': [
        contact('PHONE', '+918041234567', isPrimary: true),
        contact('WHATSAPP', 'https://wa.me/1'),
        contact('WHATSAPP', '+919845012345'),
      ],
    });
    final noWhatsApp = branchWith({
      ...signedInChanges,
      'contacts': [contact('PHONE', '+918041234567', isPrimary: true)],
    });

    expect(whatsAppNumberOf(branch), '+919845012345');
    expect(whatsAppNumberOf(noWhatsApp), isNull);
  });

  test('Directions leads to the public point only where the API offers it (LOC-05.1)', () {
    expect(directionsPointOf(branchWith(signedInChanges))?.lat, 12.935);
    expect(directionsPointOf(branchWith({'directionsAvailable': false})), isNull);
    expect(directionsPointOf(branchWith(serviceAreaChanges)), isNull);
  });

  test('the links: tel with the bare E.164, wa.me without "+", geo and the web fallback', () {
    final place = branchWith(const {}).place!;

    expect(telUri('+919845012345').toString(), 'tel:+919845012345');
    expect(whatsAppUri('+919845012345').toString(), 'https://wa.me/919845012345');
    expect(geoUri(place).toString(), 'geo:12.935,77.624?q=12.935,77.624');
    expect(
      mapsWebUri(place).toString(),
      'https://www.google.com/maps/dir/?api=1&destination=12.935%2C77.624',
    );
  });

  test('a number is shown in its groups and read digit by digit (UX review §10)', () {
    expect(groupedNumber('+919845012345'), '+91 98450 12345');
    expect(spokenNumber('+919845012345'), '9 8 4 5 0, 1 2 3 4 5');
  });

  test('the anonymous session id is a random version-4 uuid (API-21.6)', () {
    final uuidV4 = RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$');
    final random = Random(7);
    final ids = [for (var i = 0; i < 50; i++) randomUuid(random)];

    expect(ids, everyElement(matches(uuidV4)));
    expect(ids.toSet(), hasLength(50));
  });
}
