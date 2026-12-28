import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/public_branch.dart';
import 'package:itsnearby/core/profile/public_branch_reader.dart';

import '../../support/branch_profile.dart';
import '../../support/test_app.dart';

/// BUG-047: what the API really answers (API-21.1), read by the app. The recording is the API's
/// own: a backend test fails when the API answers anything else.
void main() {
  for (final (name, type, status) in [
    ('storefront', LocationType.storefront, OperationalStatus.active),
    ('serviceArea', LocationType.serviceAreaOnly, OperationalStatus.active),
    ('temporarilyClosed', LocationType.storefront, OperationalStatus.temporarilyClosed),
  ]) {
    test('reads the recorded answer "$name", leaving nothing out', () {
      final reported = collectReportedErrors();

      final branch = publicBranchOf(recordedBranch(name));

      expect(branch.locationType, type);
      expect(branch.operationalStatus, status);
      expect(branch.hours.regular, hasLength(7));
      expect(reported, isEmpty);
    });
  }

  test("the tests' own answer says what the API says of an open, managed storefront", () {
    final recorded = recordedBranch('storefront');
    final own = branchAnswer();

    expect(own.keys.toSet().difference(recorded.keys.toSet()), isEmpty);
    for (final word in ['locationType', 'contactAccess', 'managementStatus', 'operationalStatus']) {
      expect(own[word], recorded[word], reason: word);
    }
  });
}
