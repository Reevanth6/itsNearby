import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/customer/offers/branch_offers_screen.dart';
import 'package:itsnearby/features/customer/offers/offer_screen.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:material_ui/material_ui.dart';

import 'branch_profile.dart';
import 'identity_api.dart';
import 'offers.dart';
import 'test_app.dart';

/// The app with one business and its offers (ST-066 s3), opened at one of their pages as a card or
/// a row opens it.
class OffersApp {
  OffersApp._(this.tester, this.api, this.container);

  final WidgetTester tester;
  final FakeIdentityApi api;
  final ProviderContainer container;

  static final now = DateTime.utc(2026, 12, 15, 10);

  static Future<OffersApp> start(
    WidgetTester tester, {
    Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
    String? signedInAs,
    Locale locale = const Locale('en'),
    DateTime Function()? clock,
    List<Override> overrides = const [],
  }) async {
    final time = clock ?? () => now;
    final api = FakeIdentityApi(time);
    api.answers.addAll({
      branchPath: (_) => branchAnswer(),
      offerPath: (_) => offerDetailAnswer(),
      categoryPath: (_) => categoryAnswer(),
      offersPath: (_) => {
        'items': [offerCard(1), offerCard(2)],
        'nextCursor': null,
      },
      ...answers,
    });
    final container = testContainer(
      api.adapter,
      store: FakeSessionStore(refreshToken: signedInAs),
      clock: time,
      overrides: overrides,
    );
    addTearDown(container.dispose);
    await pumpApp(tester, container, locale: locale);
    return OffersApp._(tester, api, container);
  }

  static const branchPath = '/v1/branches/$branchId';
  static const offersPath = '/v1/branches/$branchId/offers';
  static const offerPath = '/v1/offers/$offerId';
  static const categoryPath = '/v1/categories/$categoryId';

  BuildContext get _context => tester.element(find.byType(Scaffold).last);

  Future<void> openOffer({String id = offerId, String branch = branchId}) async {
    OfferScreen.open(_context, offerId: id, branchId: branch);
    await settle();
  }

  Future<void> openShop() async {
    BranchProfileScreen.open(_context, branchId);
    await settle();
  }

  Future<void> openList() async {
    BranchOffersScreen.open(_context, branchId);
    await settle();
  }

  /// Signs in while sign-in is open, as its screen would, and goes back with true.
  Future<void> signIn() async {
    // Started, then pumped: its requests' timers are the test's fake ones, which only pumps move.
    final signingIn = container
        .read(sessionProvider.notifier)
        .signInWithCode('challenge-1', '123456');
    await tester.pumpAndSettle();
    await signingIn;
    tester.state<NavigatorState>(find.byType(Navigator)).pop(true);
    await settle();
  }

  /// Until the answers are shown: a signed-in read gets its token first, through timers that no
  /// frame waits for.
  Future<void> settle() async {
    for (var step = 0; step < 5; step++) {
      await tester.pump(const Duration(milliseconds: 20));
    }
    await tester.pumpAndSettle();
  }
}

/// An offer's page on a window tall enough to build all of it.
Future<OffersApp> openOfferPage(
  WidgetTester tester, {
  Map<String, Object?> offer = const {},
  Map<String, Object?> branch = const {},
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
}) async {
  // Tall enough to build the whole page.
  tester.view.physicalSize = const Size(800, 2400);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final app = await OffersApp.start(
    tester,
    answers: {
      OffersApp.offerPath: (_) => offerDetailAnswer(changes: offer),
      OffersApp.branchPath: (_) => branchAnswer(changes: branch),
      ...answers,
    },
  );
  await app.openOffer();
  return app;
}
