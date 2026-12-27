import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/isolated.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/features/customer/offers/offer_screen.dart';
import 'package:itsnearby/features/customer/offers/page_problem.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:itsnearby/features/customer/profile/not_available_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/offers.dart';
import '../../support/offers_app.dart';
import '../../support/test_app.dart';

// An offer's page when it can't be shown (ST-066 design §5; AC-7, AC-18): gone, offline and
// "couldn't load" each say so, and no old price stands in for a current one (INV-06).

const _notFound = FakeResponse(404, {'code': 'not_found'});

Never _offline(RequestOptions request) =>
    throw DioException.connectionError(requestOptions: request, reason: 'offline');

final _seller = offerDetailAnswer()['branch']! as Map<String, Object?>;

void main() {
  Future<OffersApp> open(
    WidgetTester tester,
    Map<String, FutureOr<Object?> Function(RequestOptions request)> answers,
  ) async {
    final app = await OffersApp.start(tester, answers: answers);
    await app.openOffer();
    return app;
  }

  testWidgets('one that has gone says so, and leads to what its business offers (AC-18, AC-7)', (
    tester,
  ) async {
    await open(tester, {OffersApp.offerPath: (_) => _notFound});

    expect(find.widgetWithText(PageTitle, "This isn't listed now"), findsOneWidget);
    expect(find.textContaining('₹', findRichText: true), findsNothing);
    await tester.tap(find.text('See what ${isolated('Sri Ganesh Electricals')} offers'));
    await tester.pumpAndSettle();
    expect(find.byType(BranchProfileScreen), findsOneWidget);
  });

  testWidgets('a branch with a name of its own is named with its business', (tester) async {
    await open(tester, {
      OffersApp.offerPath: (_) => _notFound,
      OffersApp.branchPath: (_) =>
          branchAnswer(changes: {'businessName': 'Lakshmi Stores', 'name': 'Jayanagar'}),
    });

    expect(find.text('See what ${isolated('Lakshmi Stores – Jayanagar')} offers'), findsOneWidget);
  });

  testWidgets('of a business that isn’t public, nothing is named (S-12)', (tester) async {
    await open(tester, {OffersApp.branchPath: (_) => _notFound});

    expect(find.text("This isn't listed now"), findsOneWidget);
    expect(find.textContaining('Samsung'), findsNothing);
    expect(find.textContaining('Ganesh'), findsNothing);
    await tester.tap(find.text('Back'));
    await tester.pumpAndSettle();
    expect(find.byType(OfferScreen), findsNothing);
  });

  testWidgets('another business’s than it was opened from isn’t shown under this one', (
    tester,
  ) async {
    await open(tester, {
      OffersApp.offerPath: (_) => offerDetailAnswer(
        changes: {
          'branch': {
            ..._seller,
            'id': '01938a1e-0000-7000-8000-000000000009',
            'name': 'Other Shop',
          },
        },
      ),
    });

    expect(find.text("This isn't listed now"), findsOneWidget);
    expect(find.text('Other Shop'), findsNothing);
    expect(find.textContaining('Samsung'), findsNothing);
  });

  testWidgets('offline it says so, with no old price, and Try again reads both (AC-18, INV-06)', (
    tester,
  ) async {
    var isOnline = false;
    final app = await open(tester, {
      OffersApp.offerPath: (request) => isOnline ? offerDetailAnswer() : _offline(request),
      OffersApp.branchPath: (request) => isOnline ? branchAnswer() : _offline(request),
    });
    expect(find.text("You're offline. Check your connection and try again."), findsOneWidget);
    expect(find.textContaining('₹', findRichText: true), findsNothing);

    isOnline = true;
    await tester.tap(find.text('Try again'));
    await app.settle();
    expect(find.text('₹1,499', findRichText: true), findsOneWidget);
    expect(find.text('Sign in to call'), findsOneWidget);
  });

  testWidgets('an answer that fails says it couldn’t be loaded, which isn’t "offline"', (
    tester,
  ) async {
    await open(tester, {
      OffersApp.offerPath: (_) => const FakeResponse(400, {'code': 'x'}),
    });

    expect(find.text("We couldn't load this page. Try again shortly."), findsOneWidget);
  });

  testWidgets('one of another shape is refused and reported, never half shown (CS-17)', (
    tester,
  ) async {
    await open(tester, {
      OffersApp.offerPath: (_) => offerDetailAnswer(changes: {'branch': null}),
    });

    expect(find.byType(PageProblem), findsOneWidget);
    expect(tester.takeException(), isFormatException);
  });

  testWidgets('grey blocks stand in while it is read, read out once (UX-ST-01)', (tester) async {
    final held = Completer<Object?>();
    final app = await open(tester, {OffersApp.offerPath: (_) => held.future});

    expect(find.byType(PageSkeleton), findsOneWidget);
    expect(find.bySemanticsLabel('Loading…'), findsOneWidget);
    held.complete(offerDetailAnswer());
    await app.settle();
    expect(find.byType(PageSkeleton), findsNothing);
  });

  testWidgets('left while it is read, both reads are cancelled (CS-41)', (tester) async {
    final held = Completer<Object?>();
    final app = await open(tester, {OffersApp.offerPath: (_) => held.future});
    final request = app.api.requestsTo(OffersApp.offerPath).single;
    expect(request.cancelToken?.isCancelled, isFalse);

    await tester.pageBack();
    await app.settle();

    expect(request.cancelToken?.isCancelled, isTrue);
    held.complete(offerDetailAnswer());
    await app.settle();
    expect(tester.takeException(), isNull);
  });

  testWidgets('Android brings the page back after ending the app (SRCH-06.1)', (tester) async {
    final app = await open(tester, const {});

    await restartFromSavedState(tester, app.container);
    await app.settle();

    expect(find.byType(OfferScreen), findsOneWidget);
    expect(find.text('Samsung 25W Super Fast Charger'), findsOneWidget);
  });

  for (final (name, arguments) in [
    ('nothing', null),
    ('an id alone', offerId),
    ('no offer', {'offerId': '', 'branchId': branchId}),
    ('no business', {'offerId': offerId, 'branchId': ''}),
  ]) {
    testWidgets('a saved route with $name is not available, without asking the API', (
      tester,
    ) async {
      final app = await OffersApp.start(tester);
      final before = app.api.adapter.requests.length;

      tester
          .state<NavigatorState>(find.byType(Navigator).first)
          .restorablePush(OfferScreen.route, arguments: arguments);
      await tester.pumpAndSettle();

      expect(find.byType(NotAvailableScreen), findsOneWidget);
      expect(app.api.adapter.requests, hasLength(before));
    });
  }
}
