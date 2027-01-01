import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/features/provider/claim/claim_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart' show Locale;

// What a claim's codes say on SCR-MP-03 (ST-054 m3a; UX U30; PO AC-m3.7): every code the API sends
// has its own line in both languages, and an unknown one is shown as sent or points at the note.

void main() {
  setUpAll(() async {
    await initializeDateFormatting('en');
    await initializeDateFormatting('kn');
  });

  final en = lookupAppLocalizations(const Locale('en'));
  final kn = lookupAppLocalizations(const Locale('kn'));

  void expectEachOwnLine(String Function(AppLocalizations, String) text, List<String> codes) {
    for (final strings in [en, kn]) {
      final lines = [for (final code in codes) text(strings, code)];
      expect(lines.toSet(), hasLength(codes.length), reason: '${strings.localeName}: one per code');
      for (final (index, line) in lines.indexed) {
        expect(line, isNot(codes[index]), reason: '${strings.localeName}: ${codes[index]}');
      }
    }
  }

  test('SM-02: every status has its line, and an unknown one is shown as sent', () {
    const statuses = [
      'DRAFT',
      'SUBMITTED',
      'IN_REVIEW',
      'INFO_REQUESTED',
      'APPROVED',
      'REJECTED',
      'APPEALED',
      'WITHDRAWN',
      'EXPIRED',
      'REVOKED',
    ];
    expectEachOwnLine(claimStatusText, statuses);
    expect(claimStatusText(en, 'ON_HOLD'), 'ON_HOLD');
  });

  test('U30: every reason code has its line; an unknown one points at the note', () {
    const reasons = [
      'INSUFFICIENT_EVIDENCE',
      'MISMATCH',
      'SUSPECTED_FRAUD',
      'DUPLICATE',
      'OTHER',
      'CONFLICT_RESOLVED',
      'MORE_EVIDENCE_NEEDED',
      'UNREADABLE_DOCUMENT',
      'NAME_MISMATCH',
      'NO_NEW_EVIDENCE',
      'DECISION_CONFIRMED',
    ];
    expectEachOwnLine(reasonText, reasons);
    expect(reasonText(en, 'NEW_CODE'), 'See the message from our team.');
    for (final reason in reasons) {
      expect(reasonText(en, reason), isNot(reasonText(en, 'NEW_CODE')), reason: reason);
    }
  });

  test('every evidence type and status has its line; an unknown one is shown as sent', () {
    expectEachOwnLine(evidenceTypeText, const [
      'GST_CERTIFICATE',
      'SHOP_ESTABLISHMENT_LICENSE',
      'UTILITY_BILL',
      'TRADE_LICENSE',
      'UDYAM_REGISTRATION',
      'STOREFRONT_PHOTO',
      'WORK_PHOTO',
    ]);
    expectEachOwnLine(evidenceStatusText, const [
      'SUBMITTED',
      'ACCEPTED',
      'INSUFFICIENT',
      'REJECTED',
    ]);
    expect(evidenceTypeText(en, 'PASSBOOK'), 'PASSBOOK');
    expect(evidenceStatusText(en, 'ON_HOLD'), 'ON_HOLD');
  });

  test("a status's colour: what waits on the claimant, what went well and what didn't", () {
    for (final (status, tone) in [
      ('INFO_REQUESTED', LabelTone.careful),
      ('APPROVED', LabelTone.good),
      ('REJECTED', LabelTone.bad),
      ('REVOKED', LabelTone.bad),
      ('IN_REVIEW', LabelTone.plain),
      ('CONFLICT_REVIEW', LabelTone.plain),
    ]) {
      expect(claimToneOf(status), tone, reason: status);
    }
  });

  test("a claimant's role", () {
    expect(relationshipText(en, 'OWNER'), 'Owner');
    expect(relationshipText(en, 'AUTHORIZED_REPRESENTATIVE'), 'Authorised representative');
  });

  test("dates are Bengaluru's", () {
    // 18:31 UTC is past midnight in Bengaluru.
    final moment = DateTime.utc(2026, 12, 30, 18, 31);
    expect(claimDateText(en, moment), '31 Dec 2026');
  });

  test('AC-m3.6: a refusal that changed nothing says why', () {
    expect(claimFailureTextOf(en, const ApiProblem(404, 'not_found')), en.mpClaimNoAccess);
    expect(en.mpClaimNoAccess, isNot(contains('branch')));
    expect(claimFailureTextOf(en, ApiProblem.network), en.mpCommonNetwork);
    expect(claimFailureTextOf(en, const ApiProblem(429, 'rate_limited')), en.mpCommonTryLater);
    expect(claimFailureTextOf(en, const ApiProblem(500, 'internal')), en.genericError);
  });
}
