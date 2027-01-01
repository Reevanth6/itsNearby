import 'dart:async';

import 'package:dio/dio.dart' show RequestOptions;
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:itsnearby/features/provider/claim/claim_screen.dart';
import 'package:itsnearby/features/provider/common/action_foot_bar.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// Opening SCR-MP-03 (ST-054 m3a) over Today, for a claim the test answers with.

String claimPath([String claimId = 'claim-1']) => '/v1/provider/claims/$claimId';

String withdrawPath([String claimId = 'claim-1']) => '${claimPath(claimId)}/withdraw';

String appealsPath([String claimId = 'claim-1']) => '${claimPath(claimId)}/appeals';

/// Today, then SCR-MP-03 for claim-1, which [claim] answers (a claim in review by default).
Future<TodayApp> openClaimScreen(
  WidgetTester tester, {
  Map<String, Object?>? claim,
  FutureOr<Object?> Function(RequestOptions request)? answer,
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
  Locale locale = const Locale('en'),
  List<Override> overrides = const [],
}) async {
  final app = await openToday(
    tester,
    locale: locale,
    overrides: overrides,
    answers: {claimPath(): answer ?? (_) => claim ?? claimDetailJson(), ...answers},
  );
  openClaim(tester.element(find.byType(Scaffold).first), 'claim-1');
  await tester.pumpAndSettle();
  return app;
}

/// The claim's reads, in order.
int claimReads(TodayApp app) =>
    app.api.requestsTo(claimPath()).where((request) => request.method == 'GET').length;

List<Object?> keysSentTo(TodayApp app, String path) => [
  for (final request in app.api.requestsTo(path)) request.headers['Idempotency-Key'],
];

Future<void> tapAndSettle(WidgetTester tester, Finder target) async {
  // A field just typed in scrolls itself into sight first.
  await tester.pumpAndSettle();
  // What stands at the page's foot is always in sight.
  if (find.ancestor(of: target, matching: find.byType(ActionFootBar)).evaluate().isEmpty) {
    await tester.scrollUntilVisible(target, 200, scrollable: find.byType(Scrollable).first);
  }
  await tester.pumpAndSettle();
  await tester.tap(target);
  await tester.pumpAndSettle();
}

/// Back at the claim screen's top, where its status and its last result are.
Future<void> scrollToTop(WidgetTester tester) async {
  await tester.drag(find.byType(Scrollable).first, const Offset(0, 5000));
  await tester.pumpAndSettle();
}

/// Withdraw, then the dialog's Withdraw.
Future<void> withdraw(WidgetTester tester) async {
  await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Withdraw claim'));
  await tester.tap(find.widgetWithText(TextButton, 'Withdraw'));
  await tester.pumpAndSettle();
}

/// "409 conflict", for a test's name.
String refusalName(FakeResponse refusal) =>
    '${refusal.statusCode} ${(refusal.body! as Map<String, Object?>)['code']}';

void goOffline(TodayApp app) => app.container.read(apiReachProvider.notifier).unreachable();

/// Leaves every screen above Today, as a back press from each would.
void leaveToToday(WidgetTester tester) =>
    tester.state<NavigatorState>(find.byType(Navigator).first).popUntil((route) => route.isFirst);

/// UX M1: each action is the list's width inside its padding, and at least 48 dp tall as drawn
/// (its Material), not only as tapped: the tap target is padded to 48 dp whatever its look.
void expectFullWidthAction(WidgetTester tester, Finder action) {
  final size = tester.getSize(find.descendant(of: action, matching: find.byType(Material)).first);
  expect(size.height, greaterThanOrEqualTo(48));
  const sides = 16 * 2;
  expect(size.width, tester.getSize(find.byType(Scaffold).last).width - sides);
}
