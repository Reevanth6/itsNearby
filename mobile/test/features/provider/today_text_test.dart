import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/provider/provider_models.dart';
import 'package:itsnearby/features/provider/today/today_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart' show Locale;

void main() {
  final strings = lookupAppLocalizations(const Locale('en'));
  final now = DateTime.utc(2026, 12, 20, 12);

  test('a status the app does not know is shown as sent, never dropped', () {
    expect(statusLabel(strings, 'BUSY'), 'Busy');
    expect(statusLabel(strings, 'ON_BREAK'), 'ON_BREAK');
  });

  test('the role names, a draft creator being the owner', () {
    expect(roleLabel(strings, BusinessRole.owner), 'Owner');
    expect(roleLabel(strings, null), 'Owner');
    expect(roleLabel(strings, BusinessRole.branchManager), 'Branch manager');
    expect(roleLabel(strings, BusinessRole.catalogEditor), 'Catalog editor');
  });

  test('a 403 for missing consents is not "no access" (security ST-054 S-6, m1 S-3)', () {
    expect(isNoAccess(const ApiProblem(404, 'not_found')), isTrue);
    expect(isNoAccess(const ApiProblem(403, 'forbidden')), isTrue);
    expect(isNoAccess(const ApiProblem(403, 'consent_required')), isFalse);
    expect(isNoAccess(const ApiProblem(409, 'conflict')), isFalse);
  });

  test('timeAgo counts minutes below an hour, then rounded hours', () {
    expect(timeAgo(strings, now, now), 'now');
    expect(
      timeAgo(strings, now.add(const Duration(minutes: 5)), now),
      'now',
      reason: 'never ahead',
    );
    expect(timeAgo(strings, now.subtract(const Duration(minutes: 1)), now), '1 minute ago');
    expect(timeAgo(strings, now.subtract(const Duration(minutes: 59)), now), '59 minutes ago');
    expect(timeAgo(strings, now.subtract(const Duration(minutes: 60)), now), '1 hour ago');
    expect(timeAgo(strings, now.subtract(const Duration(minutes: 150)), now), '3 hours ago');
  });
}
