import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'api_client.dart';

/// One policy the consent gate asks for: its version and, once set, the date it took effect.
typedef Policy = ({String version, DateTime? effectiveDate});

/// Who runs the service (BUG-098): its name, its registered office, its company number (CIN) and its
/// customer care.
typedef Operator = ({
  String legalName,
  String registeredOffice,
  String companyNumber,
  String email,
  String phone,
});

/// GET /v1/legal/policies (LEG-01, LEG-04; ST-080 design §10): the versions users accept, their
/// effective dates, the Grievance Officer's contact and who runs the service. One source, so the
/// app never shows a version users weren't asked to accept.
class LegalPolicies {
  const LegalPolicies({
    required this.terms,
    required this.privacy,
    required this.officerName,
    required this.officerEmail,
    this.officerPostalAddress,
    this.operator,
  });

  /// Null when the API gave no such policy.
  final Policy? terms;
  final Policy? privacy;
  final String officerName;
  final String officerEmail;

  /// Null from an API older than the app.
  final String? officerPostalAddress;
  final Operator? operator;

  /// An answer of another shape is an error, not a guess (CS-17).
  factory LegalPolicies.fromJson(Map<String, dynamic> json) {
    final officer = json['grievanceOfficer'];
    final policies = json['policies'];
    if (officer is! Map<String, dynamic> || policies is! List<dynamic>) {
      throw const FormatException('Legal policies of another shape');
    }
    final byType = <String, Policy>{};
    for (final (type, policy) in policies.map(_policyOf)) {
      if (byType.containsKey(type)) throw FormatException('Policy $type given twice');
      byType[type] = policy;
    }
    return LegalPolicies(
      terms: byType['TERMS'],
      privacy: byType['PRIVACY'],
      officerName: _text(officer['name']),
      officerEmail: _text(officer['email']),
      officerPostalAddress: switch (officer['postalAddress']) {
        null => null,
        final address => _text(address),
      },
      operator: switch (json['operator']) {
        null => null,
        final operator => _operatorOf(operator),
      },
    );
  }

  static Operator _operatorOf(Object? json) => json is Map<String, dynamic>
      ? (
          legalName: _text(json['legalName']),
          registeredOffice: _text(json['registeredOffice']),
          companyNumber: _text(json['companyNumber']),
          email: _text(json['customerCareEmail']),
          phone: _text(json['customerCarePhone']),
        )
      : throw const FormatException('A company of another shape');

  static (String, Policy) _policyOf(Object? json) {
    if (json is! Map<String, dynamic>) throw const FormatException('A policy of another shape');
    final effectiveDate = json['effectiveDate'];
    if (effectiveDate is! String?) {
      throw const FormatException('An effective date of another shape');
    }
    return (
      _text(json['type']),
      (
        version: _text(json['version']),
        effectiveDate: effectiveDate == null ? null : _dateOf(effectiveDate),
      ),
    );
  }

  static final _plainDate = RegExp(r'^(\d{4})-(\d{2})-(\d{2})$');

  /// A calendar date as the API means it: `yyyy-MM-dd` only, so no time zone can move it a day.
  static DateTime _dateOf(String text) {
    final parts = _plainDate.firstMatch(text);
    if (parts == null) throw FormatException('Not a plain date', text);
    final (year, month, day) = (int.parse(parts[1]!), int.parse(parts[2]!), int.parse(parts[3]!));
    final date = DateTime(year, month, day);
    // DateTime rolls 2026-02-31 over to 3 March: a date that doesn't exist is an error, not another day.
    if (date.month != month || date.day != day) throw FormatException('Not a real date', text);
    return date;
  }

  static String _text(Object? value) =>
      value is String ? value : throw const FormatException('Text expected');
}

/// The policies, read once a session: they change only with a release of the texts.
final legalPoliciesProvider = FutureProvider<LegalPolicies>((ref) async {
  final response = await ref.watch(dioProvider).get<Map<String, dynamic>>('/v1/legal/policies');
  final body = response.data;
  if (body == null) throw const FormatException('No legal policies');
  return LegalPolicies.fromJson(body);
});
