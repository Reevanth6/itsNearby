import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/legal.dart';

/// LEG-01, LEG-04 (ST-080 slice 4): the policies answer, read strictly (CS-17).
void main() {
  const officer = {'name': 'Grievance Officer (to be named)', 'email': 'grievance@example.in'};

  test('reads each policy, its effective date when set, and the officer', () {
    final legal = LegalPolicies.fromJson({
      'policies': [
        {'type': 'TERMS', 'version': '1.0', 'effectiveDate': '2026-12-01'},
        {'type': 'PRIVACY', 'version': '1.1', 'effectiveDate': null},
      ],
      'grievanceOfficer': officer,
    });

    expect(legal.terms, (version: '1.0', effectiveDate: DateTime(2026, 12, 1)));
    expect(legal.privacy, (version: '1.1', effectiveDate: null));
    expect(legal.officerName, 'Grievance Officer (to be named)');
    expect(legal.officerEmail, 'grievance@example.in');
  });

  const company = {
    'legalName': 'Example Services Private Limited',
    'registeredOffice': '1 Test Road, Bengaluru 560001',
    'companyNumber': 'U00000KA2027PTC000000',
    'customerCareEmail': 'care@example.in',
    'customerCarePhone': '080 0000 0000',
  };

  test('BUG-098: reads who runs the service, and the officer’s postal address', () {
    final legal = LegalPolicies.fromJson({
      'policies': <Object>[],
      'grievanceOfficer': {...officer, 'postalAddress': '2 Test Road'},
      'operator': company,
    });

    expect(legal.officerPostalAddress, '2 Test Road');
    expect(legal.operator, (
      legalName: 'Example Services Private Limited',
      registeredOffice: '1 Test Road, Bengaluru 560001',
      companyNumber: 'U00000KA2027PTC000000',
      email: 'care@example.in',
      phone: '080 0000 0000',
    ));
  });

  test('BUG-098: an API older than the app names no company and no address', () {
    final legal = LegalPolicies.fromJson({'policies': <Object>[], 'grievanceOfficer': officer});

    expect(legal.operator, isNull);
    expect(legal.officerPostalAddress, isNull);
  });

  test('a policy the API leaves out is unknown', () {
    final legal = LegalPolicies.fromJson({'policies': <Object>[], 'grievanceOfficer': officer});

    expect(legal.terms, isNull);
    expect(legal.privacy, isNull);
  });

  for (final (name, json) in [
    ('no officer', {'policies': <Object>[]}),
    (
      'a postal address that is not text',
      {
        'policies': <Object>[],
        'grievanceOfficer': {...officer, 'postalAddress': 1},
      },
    ),
    (
      'a company that is not an object',
      {'policies': <Object>[], 'grievanceOfficer': officer, 'operator': 'Example'},
    ),
    (
      'a company without its office',
      {
        'policies': <Object>[],
        'grievanceOfficer': officer,
        'operator': {...company, 'registeredOffice': null},
      },
    ),
    ('no list', {'policies': 'TERMS', 'grievanceOfficer': officer}),
    (
      'a policy that is not an object',
      {
        'policies': ['TERMS'],
        'grievanceOfficer': officer,
      },
    ),
    (
      'a date that is not text',
      {
        'policies': [
          {'type': 'TERMS', 'version': '1.0', 'effectiveDate': 20261201},
        ],
        'grievanceOfficer': officer,
      },
    ),
    (
      'a timestamp for a date',
      {
        'policies': [
          {'type': 'TERMS', 'version': '1.0', 'effectiveDate': '2026-12-01T18:30:00Z'},
        ],
        'grievanceOfficer': officer,
      },
    ),
    (
      'a date that does not exist',
      {
        'policies': [
          {'type': 'TERMS', 'version': '1.0', 'effectiveDate': '2026-02-31'},
        ],
        'grievanceOfficer': officer,
      },
    ),
    (
      'the same policy twice',
      {
        'policies': [
          {'type': 'TERMS', 'version': '1.0', 'effectiveDate': null},
          {'type': 'TERMS', 'version': '2.0', 'effectiveDate': null},
        ],
        'grievanceOfficer': officer,
      },
    ),
    (
      'a version that is not text',
      {
        'policies': [
          {'type': 'TERMS', 'version': 1, 'effectiveDate': null},
        ],
        'grievanceOfficer': officer,
      },
    ),
  ]) {
    test('an answer with $name is an error', () {
      expect(() => LegalPolicies.fromJson(json), throwsFormatException);
    });
  }
}
