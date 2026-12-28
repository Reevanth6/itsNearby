import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/public_branch_reader.dart';
import 'package:itsnearby/core/report/report.dart';

import '../../support/branch_profile.dart';

/// ST-071 design §1, §2 (DEC-093): the same choices as the web's `report.test.ts`.
void main() {
  List<String> reasonsOf(Map<String, Object?> changes) => [
    for (final reason in shopReasonsOf(publicBranchOf(branchAnswer(changes: changes))))
      reason.apiName,
  ];

  test("what can be wrong depends on where a shop is, or goes", () {
    expect(reasonsOf(const {}), [
      'WRONG_PHONE',
      'WRONG_LOCATION',
      'WRONG_HOURS',
      'PERMANENTLY_CLOSED',
      'SUSPICIOUS_BEHAVIOR',
      'OTHER',
    ]);
    expect(
      reasonsOf(serviceAreaChanges),
      allOf(contains('WRONG_COVERAGE'), isNot(contains('WRONG_LOCATION'))),
    );
    expect(
      reasonsOf(const {'locationType': 'HYBRID'}),
      containsAllInOrder(['WRONG_LOCATION', 'WRONG_COVERAGE']),
    );
  });

  test("a shop that has closed for good isn't said to close, and can't answer", () {
    const closed = {'operationalStatus': 'PERMANENTLY_CLOSED'};
    expect(reasonsOf(closed), isNot(contains('PERMANENTLY_CLOSED')));
    expect(canShopAnswer(publicBranchOf(branchAnswer(changes: closed))), isFalse);
    expect(canShopAnswer(publicBranchOf(branchAnswer())), isTrue);
    // Nobody runs it now, or nobody has yet.
    for (final status in ['UNMANAGED', 'NEVER_MANAGED']) {
      final branch = publicBranchOf(branchAnswer(changes: {'managementStatus': status}));
      expect(canShopAnswer(branch), isFalse, reason: status);
    }
  });

  test('only staff read of a possible fraud, and of something else', () {
    expect(ReportReason.values.where((reason) => reason.isStaffOnly), [
      ReportReason.suspicious,
      ReportReason.other,
    ]);
  });
}
