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

  test('a policy the API leaves out is unknown', () {
    final legal = LegalPolicies.fromJson({'policies': <Object>[], 'grievanceOfficer': officer});

    expect(legal.terms, isNull);
    expect(legal.privacy, isNull);
  });

  for (final (name, json) in [
    ('no officer', {'policies': <Object>[]}),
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
