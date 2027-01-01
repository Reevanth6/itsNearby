import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/provider_models.dart';
import 'package:itsnearby/features/provider/today/today_rules.dart';

import 'provider_fixtures.dart';

void main() {
  group('verificationOf (UX M1)', () {
    final unverified = business(verificationStatus: 'UNVERIFIED');

    test('follows the business when the caller has no claim on it', () {
      expect(verificationOf(unverified, null), isA<NotSubmitted>());
      expect(
        verificationOf(business(verificationStatus: 'PENDING'), null),
        isA<BeingChecked>().having((state) => state.claimId, 'claimId', isNull),
      );
      expect(verificationOf(business(), null), isA<Verified>());
      expect(verificationOf(business(verificationStatus: 'REVOKED'), null), isA<Revoked>());
      expect(
        verificationOf(business(verificationStatus: 'REJECTED'), null),
        isA<NotApproved>().having((state) => state.claimId, 'claimId', isNull),
      );
      expect(
        verificationOf(business(verificationStatus: 'SOMETHING_NEW'), null),
        isA<OtherVerification>().having((state) => state.status, 'status', 'SOMETHING_NEW'),
      );
    });

    test("the caller's own claim tells the state of a business not verified", () {
      expect(
        verificationOf(unverified, claim(status: 'INFO_REQUESTED')),
        isA<NeedsInformation>().having((state) => state.claimId, 'claimId', 'claim-1'),
      );
      expect(
        verificationOf(unverified, claim(status: 'REJECTED')),
        isA<NotApproved>().having((state) => state.claimId, 'claimId', 'claim-1'),
      );
      for (final status in ['SUBMITTED', 'IN_REVIEW', 'APPEALED']) {
        expect(
          verificationOf(unverified, claim(status: status)),
          isA<BeingChecked>().having((state) => state.claimId, 'claimId', 'claim-1'),
          reason: status,
        );
      }
      expect(verificationOf(unverified, claim(status: 'WITHDRAWN')), isA<NotSubmitted>());
    });

    test('a verified business stays verified whatever an old claim says', () {
      expect(verificationOf(business(), claim(status: 'REJECTED')), isA<Verified>());
    });

    test('a suspension comes before everything (UX M1)', () {
      expect(
        verificationOf(business(operationalStatus: 'SUSPENDED'), claim(status: 'INFO_REQUESTED')),
        isA<Suspended>(),
      );
    });
  });

  test("claimOn takes the newest of the caller's claims on that business", () {
    final claims = [
      claim(id: 'other', businessId: 'business-2'),
      claim(id: 'newest'),
      claim(id: 'older'),
    ];

    expect(claimOn(business(), claims)?.id, 'newest');
    expect(claimOn(business(id: 'business-3'), claims), isNull);
  });

  test('a business is private until it is verified (02 PROV-02, AC-m1.5)', () {
    expect(isPrivateUntilVerified(business(verificationStatus: 'PENDING')), isTrue);
    expect(isPrivateUntilVerified(business()), isFalse);
  });

  test('attentionOf lists each item of each branch in the web order (AC-m1.7)', () {
    final all = branch(
      publishBlockers: ['HOURS', 'PHOTO'],
      hasHours: false,
      isLocationWaiting: true,
    );
    final fine = branch(id: 'branch-2');

    final items = attentionOf([all, fine]);

    expect(items.map((item) => item.runtimeType), [NotPublishable, LocationWaiting, NoHours]);
    expect((items.first as NotPublishable).missingCount, 2);
    expect(items.every((item) => item.branch == all), isTrue);
  });

  group('the place to confirm at the shop (ADR-13 safeguard 3, ST-119)', () {
    final typed = branch(id: 'typed', isLocationApproximate: true);

    test('comes after what else needs doing', () {
      final noHours = branch(id: 'no-hours', hasHours: false);

      final items = attentionOf([typed, noHours]);

      expect(items.map((item) => item.runtimeType), [NoHours, LocationToConfirm]);
      expect(items.last.branch, typed);
    });

    test('is asked for only once customers see the shop and no new place is being checked', () {
      final others = [
        branch(),
        branch(status: 'DRAFT', isLocationApproximate: true),
        branch(isLocationApproximate: true, isLocationWaiting: true),
      ];

      final items = attentionOf(others);

      expect(items.map((item) => item.runtimeType), [LocationWaiting]);
    });
  });

  group('the live status at a moment (INV-06, AC-m1.6)', () {
    final now = DateTime.utc(2026, 12, 20, 12);

    test('is current only while the server says so and before it ends', () {
      expect(isLiveNow(live(expiresAt: now.add(const Duration(minutes: 1))), now), isTrue);
      expect(isLiveNow(live(expiresAt: now), now), isFalse);
      expect(
        isLiveNow(live(expiresAt: now.add(const Duration(hours: 1)), isCurrent: false), now),
        isFalse,
      );
    });

    test('an ended one is "recently ended" for a day, then history', () {
      final current = branch(
        id: 'current',
        liveStatus: live(expiresAt: now.add(const Duration(hours: 1))),
      );
      final ended = branch(
        id: 'ended',
        liveStatus: live(expiresAt: now.subtract(recentlyEndedFor)),
      );
      final old = branch(
        id: 'old',
        liveStatus: live(expiresAt: now.subtract(recentlyEndedFor + const Duration(minutes: 1))),
      );
      final none = branch(id: 'none');

      expect(recentlyEndedOf([current, ended, old, none], now).map((branch) => branch.id), [
        'ended',
      ]);
    });
  });

  test('nextEndOf is when the first current status ends', () {
    final now = DateTime.utc(2026, 12, 20, 12);
    final later = branch(
      id: 'later',
      liveStatus: live(expiresAt: now.add(const Duration(hours: 2))),
    );
    final sooner = branch(
      id: 'sooner',
      liveStatus: live(expiresAt: now.add(const Duration(hours: 1))),
    );
    final ended = branch(
      id: 'ended',
      liveStatus: live(expiresAt: now),
    );

    expect(nextEndOf([later, sooner, ended, branch()], now), now.add(const Duration(hours: 1)));
    expect(nextEndOf([later], now), now.add(const Duration(hours: 2)));
    expect(nextEndOf([ended, branch()], now), isNull);
  });

  test("the branch is named by its area, or by its own name when that doesn't tell it", () {
    BranchSummary at(String id, String? locality) => BranchSummary(
      id: id,
      name: 'Shop $id',
      nameKn: null,
      status: 'PUBLISHED',
      localityName: locality,
      publishBlockers: const [],
      hasHours: true,
      isLocationWaiting: false,
      isLocationApproximate: false,
      liveStatus: null,
      liveStatusTag: 'none',
    );
    final jayanagar = at('a', 'Jayanagar');
    final domlur = at('b', 'Domlur');

    expect(branchPlaceOf(jayanagar, [jayanagar, domlur], 'en'), 'Jayanagar');
    expect(branchPlaceOf(jayanagar, [jayanagar, domlur, at('c', 'Jayanagar')], 'en'), 'Shop a');
    expect(branchPlaceOf(at('d', null), [at('d', null)], 'en'), 'Shop d');
  });

  test('who may set a live status (branch.status.set)', () {
    expect(maySetLiveStatus(business(roles: {})), isTrue, reason: "a draft's creator");
    expect(maySetLiveStatus(business()), isTrue);
    expect(maySetLiveStatus(business(roles: {BusinessRole.branchManager})), isTrue);
    expect(maySetLiveStatus(business(roles: {BusinessRole.catalogEditor})), isFalse);
  });

  test('why the live-status buttons are off', () {
    final published = branch();
    expect(liveStatusBlockOf(business(), published), isNull);
    expect(liveStatusBlockOf(business(), branch(status: 'DRAFT')), LiveStatusBlock.draftBranch);
    expect(
      liveStatusBlockOf(business(operationalStatus: 'SUSPENDED'), published),
      LiveStatusBlock.suspended,
    );
    for (final closed in ['TEMPORARILY_CLOSED', 'PERMANENTLY_CLOSED']) {
      expect(
        liveStatusBlockOf(business(operationalStatus: closed), published),
        LiveStatusBlock.closedBusiness,
      );
    }
  });
}
