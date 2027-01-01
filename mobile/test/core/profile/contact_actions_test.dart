import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/contact_actions.dart';
import 'package:itsnearby/core/profile/public_branch.dart';
import 'package:itsnearby/core/profile/public_branch_reader.dart';
import 'package:itsnearby/core/search/search_values.dart';
import 'package:itsnearby/core/session.dart';

import '../../support/branch_profile.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';
import '../../support/url_launcher.dart';

const _clicks = '/v1/events/contact-click';

/// Call, WhatsApp, Directions and the website as they leave the app, and the click that each but
/// the last sends (design ST-043 §4, API-21.6; architect §9, security review S-5; ST-121 §10).
void main() {
  late FakeIdentityApi api;
  late ProviderContainer container;

  setUp(() {
    final now = DateTime.utc(2026, 12, 15, 10);
    api = FakeIdentityApi(() => now)..missingConsents = const [];
    container = testContainer(api.adapter, clock: () => now);
    addTearDown(container.dispose);
  });

  Future<void> signIn() => container.read(sessionProvider.notifier).signInWithCode('c-1', '123456');

  PublicBranch signedInBranch([Map<String, Object?> changes = const {}]) =>
      publicBranchOf(branchAnswer(changes: {...signedInChanges, ...changes}));

  group('a click (API-21.6)', () {
    test('is sent with the token held now, the anonymous id and the placement', () async {
      await signIn();

      recordContactClick(container.read, branchId, ContactAction.whatsApp, (
        resultKind: ResultKind.exactOffer,
        rankPosition: 3,
      ));
      await pumpEventQueue();

      final click = api.requestsTo(_clicks).single;
      expect(click.method, 'POST');
      expect(click.headers['Authorization'], 'Bearer access-for-refresh-1');
      expect(click.data, {
        'branchId': branchId,
        'kind': 'WHATSAPP',
        'anonSessionId': container.read(anonSessionIdProvider),
        'resultKind': 'EXACT_OFFER',
        'rankPosition': 3,
      });
    });

    test('from the profile carries no placement, and the same id all run long', () async {
      await signIn();

      recordContactClick(container.read, branchId, ContactAction.call);
      recordContactClick(container.read, branchId, ContactAction.directions);
      await pumpEventQueue();

      final clicks = api.requestsTo(_clicks);
      expect(clicks.map((click) => (click.data as Map)['kind']), ['CALL', 'DIRECTIONS']);
      expect(clicks.first.data, isNot(contains('resultKind')));
      expect(clicks.first.data, isNot(contains('rankPosition')));
      expect(
        (clicks.first.data as Map)['anonSessionId'],
        (clicks.last.data as Map)['anonSessionId'],
      );
    });

    test('is not sent for a guest', () async {
      recordContactClick(container.read, branchId, ContactAction.call);
      await pumpEventQueue();

      expect(api.requestsTo(_clicks), isEmpty);
    });

    test('that fails is dropped: never retried, refreshed or reported (S-5)', () async {
      final reported = collectReportedErrors();
      await signIn();
      api.answers[_clicks] = (_) => problem(401, 'unauthorized');

      recordContactClick(container.read, branchId, ContactAction.call);
      await pumpEventQueue();

      expect(api.requestsTo(_clicks), hasLength(1));
      expect(api.requestsTo('/v1/auth/token/refresh'), isEmpty);
      expect(reported, isEmpty);
    });
  });

  group('opening', () {
    test('an app that refuses, or none, is not opened', () async {
      mockUrlLauncher(answer: (_) => throw PlatformException(code: 'ACTIVITY_NOT_FOUND'));

      expect(await openExternally(Uri.parse('tel:+919845012345')), isFalse);
    });

    test("Directions offers the phone's own maps app, else the web's link (ADR-13.3)", () async {
      final opened = mockUrlLauncher(answer: (url) => !url.startsWith('geo:'));
      final place = signedInBranch().place!;

      expect(await openDirections(place), isTrue);
      expect(opened, [
        'geo:12.935,77.624?q=12.935,77.624',
        'https://www.google.com/maps/dir/?api=1&destination=12.935%2C77.624',
      ]);
    });

    test('Directions with a maps app opens only that', () async {
      final opened = mockUrlLauncher();

      expect(await openDirections(signedInBranch().place!), isTrue);
      expect(opened, hasLength(1));
    });
  });

  group('a contact action', () {
    test('opens the dialer, WhatsApp, maps or the browser, and counts all but the last', () async {
      final opened = mockUrlLauncher();
      await signIn();
      final branch = signedInBranch(websiteChanges);

      for (final action in ContactAction.values) {
        expect(await openContact(container.read, branch, action), ContactOutcome.opened);
      }
      await pumpEventQueue();

      expect(opened, [
        'tel:+919845012345',
        'https://wa.me/919845012345',
        'geo:12.935,77.624?q=12.935,77.624',
        'https://sriganesh.example.in/shop',
      ]);
      expect(api.requestsTo(_clicks).map((click) => (click.data as Map)['kind']), [
        'CALL',
        'WHATSAPP',
        'DIRECTIONS',
      ]);
    });

    test('with nothing to open says why, and counts nothing', () async {
      final opened = mockUrlLauncher();
      await signIn();
      final noContacts = signedInBranch({'contacts': <Object>[]});
      final serviceArea = signedInBranch(serviceAreaChanges);

      expect(
        await openContact(container.read, noContacts, ContactAction.call),
        ContactOutcome.noPhone,
      );
      expect(
        await openContact(container.read, noContacts, ContactAction.whatsApp),
        ContactOutcome.noPhone,
      );
      expect(
        await openContact(container.read, serviceArea, ContactAction.directions),
        ContactOutcome.noDirections,
      );
      expect(
        await openContact(container.read, serviceArea, ContactAction.website),
        ContactOutcome.noWebsite,
      );
      await pumpEventQueue();

      expect(opened, isEmpty);
      expect(api.requestsTo(_clicks), isEmpty);
    });

    test('for a business that closed for good opens nothing (DEC-034)', () async {
      final opened = mockUrlLauncher();
      await signIn();
      final closed = signedInBranch({'operationalStatus': 'PERMANENTLY_CLOSED'});

      expect(
        await openContact(container.read, closed, ContactAction.call),
        ContactOutcome.notOpened,
      );
      await pumpEventQueue();

      expect(opened, isEmpty);
      expect(api.requestsTo(_clicks), isEmpty);
    });

    test('that no app takes is not opened, but the tap still counts', () async {
      mockUrlLauncher(answer: (_) => false);
      await signIn();

      expect(
        await openContact(container.read, signedInBranch(), ContactAction.call),
        ContactOutcome.notOpened,
      );
      await pumpEventQueue();

      expect(api.requestsTo(_clicks), hasLength(1));
    });
  });
}
