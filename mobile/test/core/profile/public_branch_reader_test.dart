import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/public_branch.dart';
import 'package:itsnearby/core/profile/public_branch_reader.dart';

import '../../support/branch_profile.dart';
import '../../support/test_app.dart';

/// Design ST-043 §3 (API-21.1, CS-17): the profile answer read field by field, with LOC-05 and
/// ADR-12 held on the phone whatever the API sends.
void main() {
  PublicBranch read(Map<String, Object?> changes) => publicBranchOf(branchAnswer(changes: changes));

  Matcher wrongField(String field) =>
      throwsA(isA<FormatException>().having((error) => error.message, 'message', field));

  test('reads a storefront as the API sends it', () {
    final branch = read(const {});

    expect(branch.id, branchId);
    expect(branch.slug, 'sri-ganesh-electricals-koramangala');
    expect(branch.name, 'Sri Ganesh Electricals');
    expect(branch.nameKn, 'ಶ್ರೀ ಗಣೇಶ್ ಎಲೆಕ್ಟ್ರಿಕಲ್ಸ್');
    expect(branch.businessNameKn, isNull);
    expect(branch.description, 'Wiring, fans and repairs since 1998.');
    expect(
      [for (final category in branch.categories) category.name],
      ['Electricians', 'Electrical shops'],
    );
    expect(branch.categories.first.nameKn, 'ಎಲೆಕ್ಟ್ರಿಷಿಯನ್');
    expect(branch.locationType, LocationType.storefront);
    expect(branch.place?.lat, 12.935);
    expect(branch.place?.addressText, '80 Feet Road, Koramangala');
    expect(branch.serviceArea, isNull);
    expect(branch.isContactAvailable, isFalse);
    expect(branch.contacts, isEmpty);
    expect(branch.isDirectionsAvailable, isTrue);
    expect(branch.hours.regular, hasLength(5));
    expect(branch.hours.openNow, isTrue);
    expect(branch.hours.nextChange?.at, DateTime.utc(2026, 12, 15, 12, 30));
    expect(branch.hours.nextChange?.isOpenAfter, isFalse);
    expect(branch.liveStatus, isNull);
    expect(branch.isVerifiedProvider, isTrue);
    expect(branch.isUnmanaged, isFalse);
    expect(branch.operationalStatus, OperationalStatus.active);
  });

  test("reads a signed-in user's contacts", () {
    final branch = read(signedInChanges);

    expect(branch.isContactAvailable, isTrue);
    expect(
      [for (final contact in branch.contacts) contact.kind],
      [ContactKind.phone, ContactKind.whatsApp],
    );
    expect(branch.contacts.first.value, '+919845012345');
    expect(branch.contacts.first.isPrimary, isTrue);
  });

  test("reads a service area's localities and radius, with no point", () {
    final branch = read(serviceAreaChanges);

    expect(branch.locationType, LocationType.serviceAreaOnly);
    expect(branch.place, isNull);
    expect(branch.serviceArea?.localityNames, ['Koramangala', 'HSR Layout']);
    expect(branch.serviceArea?.approxRadiusKm, 6);
    expect(branch.isDirectionsAvailable, isFalse);
  });

  test('a listing nobody has managed yet has no notice: only an UNMANAGED one has (03 §4.7)', () {
    expect(read(const {'managementStatus': 'NEVER_MANAGED'}).isUnmanaged, isFalse);
  });

  test('reads a live status and an unmanaged listing', () {
    final branch = read(const {
      'managementStatus': 'UNMANAGED',
      'liveStatus': {
        'status': 'BUSY',
        'isCurrent': true,
        'setAt': '2026-12-15T09:00:00Z',
        'expiresAt': '2026-12-15T11:00:00Z',
      },
    });

    expect(branch.isUnmanaged, isTrue);
    expect(branch.liveStatus?.status, LiveStatusValue.busy);
    expect(branch.liveStatus?.isCurrent, isTrue);
    expect(branch.liveStatus?.expiresAt, DateTime.utc(2026, 12, 15, 11));
  });

  test('reads special hours, and hours not provided', () {
    final branch = read({
      'hours': weekdayHours(
        openNow: null,
        nextChangeAt: null,
        special: [
          {
            'dateFrom': '2026-12-25',
            'dateTo': '2026-12-25',
            'kind': 'SPECIAL_HOURS',
            'opensAt': '10:00',
            'closesAt': '24:00',
            'note': 'Christmas',
          },
          {'dateFrom': '2026-12-31', 'dateTo': '2027-01-01', 'kind': 'CLOSED'},
        ],
      ),
    });

    expect(branch.hours.openNow, isNull);
    expect(branch.hours.nextChange, isNull);
    expect(branch.hours.special.first.closesAt, '24:00');
    expect(branch.hours.special.first.note, 'Christmas');
    expect(branch.hours.special.last.opensAt, isNull);
    expect(branch.hours.special.last.note, isNull);
  });

  group('LOC-05 and ADR-12 on the phone', () {
    test("a service area's point is never kept, and is reported", () {
      final reported = collectReportedErrors();

      final branch = read({
        ...serviceAreaChanges,
        'publicLocation': {'lat': 12.9, 'lon': 77.6, 'addressText': '12 Private Street'},
        'directionsAvailable': true,
      });

      expect(branch.place, isNull);
      expect(branch.isDirectionsAvailable, isFalse);
      expect(reported, hasLength(1));
      expect('${reported.single.exception}', isNot(contains('Private')));
    });

    test("a guest's answer never keeps a contact, and is reported", () {
      final reported = collectReportedErrors();

      final branch = read({...signedInChanges, 'contactAccess': 'SIGN_IN_REQUIRED'});

      expect(branch.contacts, isEmpty);
      expect(reported, hasLength(1));
      expect('${reported.single.exception}', isNot(contains('9845')));
    });

    test("a guest's answer never keeps a website, and is reported (ST-121)", () {
      final reported = collectReportedErrors();

      final branch = read(websiteChanges);

      expect(branch.hasWebsite, isTrue);
      expect(branch.website, isNull);
      expect(reported, hasLength(1));
      expect('${reported.single.exception}', isNot(contains('sriganesh')));
    });
  });

  group('the website staff approved (ST-121)', () {
    test('is kept for a signed-in user; an API that says nothing of one has none', () {
      final branch = read(const {...signedInChanges, ...websiteChanges});

      expect(branch.hasWebsite, isTrue);
      expect(branch.website.toString(), 'https://sriganesh.example.in/shop');
      expect(read(signedInChanges).hasWebsite, isFalse);
      expect(read(signedInChanges).website, isNull);
    });

    for (final sent in [
      'http://sriganesh.example.in',
      'tel:+919845012345',
      'intent://scan/#Intent;scheme=zxing;end',
      'https:///shop',
      'https://[broken',
    ]) {
      test('$sent is no page to open: left out, and reported without it', () {
        final reported = collectReportedErrors();

        expect(read({...signedInChanges, 'website': sent}).website, isNull);
        expect('${reported.single.exception}', contains('PublicBranch.website: '));
        expect('${reported.single.exception}', isNot(contains(sent)));
      });
    }
  });

  group(
    'a word from an API newer than the app is reported, and the page still shows (BUG-047)',
    () {
      const live = {
        'status': 'ON_A_BREAK',
        'isCurrent': true,
        'setAt': '2026-12-15T09:00:00Z',
        'expiresAt': '2026-12-15T11:00:00Z',
      };
      for (final (field, changes) in <(String, Map<String, Object?>)>[
        ('managementStatus', {'managementStatus': 'ON_A_BREAK'}),
        ('operationalStatus', {'operationalStatus': 'ON_A_BREAK'}),
        ('status', {'liveStatus': live}),
      ]) {
        test(field, () {
          final reported = collectReportedErrors();

          final branch = read(changes);

          expect(branch.isUnmanaged, isFalse);
          expect(branch.operationalStatus, OperationalStatus.active);
          expect(branch.liveStatus, isNull);
          expect('${reported.single.exception}', contains('PublicBranch.$field: '));
          expect('${reported.single.exception}', isNot(contains('BREAK')));
        });
      }
    },
  );

  group('an answer of another shape names the field, never its value', () {
    for (final (field, changes) in <(String, Map<String, Object?>)>[
      ('PublicBranch.id', {'id': ''}),
      ('PublicBranch.name', {'name': 42}),
      ('PublicBranch.nameKn', {'nameKn': 42}),
      ('PublicBranch.locationType', {'locationType': 'MOBILE'}),
      ('PublicBranch.contactAccess', {'contactAccess': 'MAYBE'}),
      ('PublicBranch.managementStatus', {'managementStatus': null}),
      ('PublicBranch.operationalStatus', {'operationalStatus': null}),
      ('PublicBranch.directionsAvailable', {'directionsAvailable': 'yes'}),
      ('PublicBranch.categories', {'categories': null}),
      ('PublicBranch.hours', {'hours': <Object>[]}),
      ('PublicBranch.publicLocation', {'publicLocation': 'here'}),
      (
        'PublicBranch.lat',
        {
          'publicLocation': {'lat': '12.9', 'lon': 77.6},
        },
      ),
      (
        'PublicBranch.publicLocation',
        {
          'publicLocation': {'lat': double.infinity, 'lon': 77.6},
        },
      ),
      (
        'PublicBranch.publicLocation',
        {
          'publicLocation': {'lat': 12.9, 'lon': double.nan},
        },
      ),
      ('PublicBranch.serviceArea', {'serviceArea': 'Koramangala'}),
      (
        'PublicBranch.serviceArea',
        {
          'serviceArea': {'localityNames': <String>[], 'approxRadiusKm': -1},
        },
      ),
      (
        'PublicBranch.approxRadiusKm',
        {
          'serviceArea': {'localityNames': <String>[], 'approxRadiusKm': 1.5},
        },
      ),
      ('PublicBranch.liveStatus', {'liveStatus': 'BUSY'}),
      (
        'PublicBranch.status',
        {
          'liveStatus': {'status': 42, 'isCurrent': true, 'expiresAt': '2026-12-15T11:00:00Z'},
        },
      ),
      (
        'PublicBranch.expiresAt',
        {
          'liveStatus': {'status': 'BUSY', 'isCurrent': true, 'expiresAt': 'soon'},
        },
      ),
      (
        'PublicBranch.openNow',
        {
          'hours': {...weekdayHours(), 'openNow': 'yes'},
        },
      ),
      (
        'PublicBranch.at',
        {
          'hours': {
            ...weekdayHours(),
            'nextChange': {'at': 42, 'isOpenAfter': true},
          },
        },
      ),
    ]) {
      test('$field: $changes', () {
        expect(() => read(changes), wrongField(field));
      });
    }
  });

  test('an item of another shape is left out and reported', () {
    final reported = collectReportedErrors();

    final branch = read({
      'categories': [
        {'id': 'cat-1', 'name': 'Electricians'},
        {'id': 'cat-2', 'name': ''},
        'Plumbers',
      ],
      'contactAccess': 'AVAILABLE',
      'contacts': [
        {'kind': 'PHONE', 'value': '+919845012345', 'isPrimary': true},
        {'kind': 'FAX', 'value': '+918012345678', 'isPrimary': false},
        {'kind': 'PHONE', 'value': '', 'isPrimary': false},
        {'kind': 'PHONE', 'value': '+918012345678', 'isPrimary': 'no'},
        'phone',
      ],
      'serviceArea': {
        'localityNames': ['Koramangala', '', 7],
      },
      'hours':
          weekdayHours(
              special: [
                {'dateFrom': '2026-12-25', 'dateTo': '2026-12-25', 'kind': 'CLOSED'},
                {'dateFrom': '25-12-2026', 'dateTo': '2026-12-25', 'kind': 'CLOSED'},
                {'dateFrom': '2026-12-25', 'dateTo': 'Christmas', 'kind': 'CLOSED'},
                {
                  'dateFrom': '2026-12-25',
                  'dateTo': '2026-12-25',
                  'kind': 'SPECIAL_HOURS',
                  'opensAt': '9',
                },
                {
                  'dateFrom': '2026-12-25',
                  'dateTo': '2026-12-25',
                  'kind': 'SPECIAL_HOURS',
                  'opensAt': '09:00',
                  'closesAt': 1800,
                },
                'closed',
              ],
            )
            ..['regular'] = [
              {'scheduleKind': 'OPENING', 'dayOfWeek': 1, 'opensAt': '09:00', 'closesAt': '18:00'},
              {'scheduleKind': 'OPENING', 'dayOfWeek': 0, 'opensAt': '09:00', 'closesAt': '18:00'},
              {'scheduleKind': 'OPENING', 'dayOfWeek': 8, 'opensAt': '09:00', 'closesAt': '18:00'},
              {'scheduleKind': 'OPENING', 'dayOfWeek': 2, 'opensAt': '9:00', 'closesAt': '18:00'},
              {'scheduleKind': 'OPENING', 'dayOfWeek': 2, 'opensAt': '09:00', 'closesAt': '24:01'},
              {
                'scheduleKind': 'OPENING',
                'dayOfWeek': '3',
                'opensAt': '09:00',
                'closesAt': '18:00',
              },
            ],
    });

    expect([for (final category in branch.categories) category.name], ['Electricians']);
    expect(branch.contacts, hasLength(1));
    expect(branch.serviceArea?.localityNames, ['Koramangala']);
    expect(branch.serviceArea?.approxRadiusKm, isNull);
    expect(branch.hours.special, hasLength(1));
    expect(branch.hours.regular, hasLength(1));
    expect(
      [for (final error in reported) '${error.exception}'],
      [
        'FormatException: PublicBranch.categories: 2 left out',
        'FormatException: PublicBranch.localityNames: 2 left out',
        'FormatException: PublicBranch.contacts: 4 left out',
        'FormatException: PublicBranch.regular: 5 left out',
        'FormatException: PublicBranch.special: 5 left out',
      ],
    );
  });
}
