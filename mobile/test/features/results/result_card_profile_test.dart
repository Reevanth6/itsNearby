import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/test_app.dart';
import 'results_test_app.dart';

/// Design ST-043 §1 item 4: a result card opens its branch's profile, by touch and by TalkBack,
/// and Android brings the profile back after ending the app (SRCH-06.1).
void main() {
  Future<ResultsApp> openResults(WidgetTester tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(1, kind: 'PROVIDER', changes: const {'branchId': branchId}),
      ]),
    );
    app.identity.answers['/v1/branches/$branchId'] = (_) => branchAnswer();
    await app.search('electrician');
    return app;
  }

  testWidgets('a tap on a card opens its profile, and Back comes back to the list', (tester) async {
    final app = await openResults(tester);

    await tester.tap(find.text('Shop 1'));
    await tester.pumpAndSettle();

    expect(find.byType(BranchProfileScreen), findsOneWidget);
    expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
    expect(app.identity.requestsTo('/v1/branches/$branchId'), hasLength(1));

    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.byType(ResultsScreen), findsOneWidget);
    expect(find.text('Shop 1'), findsOneWidget);
  });

  testWidgets("a card is a button to TalkBack, and its tap opens the profile", (tester) async {
    final semantics = tester.ensureSemantics();
    await openResults(tester);
    final card = find.bySemanticsLabel(RegExp('^Shop 1'));

    expect(tester.getSemantics(card), matchesSemantics(isButton: true, hasTapAction: true));
    tester.semantics.tap(find.semantics.byLabel(RegExp('^Shop 1')));
    await tester.pumpAndSettle();

    expect(find.byType(BranchProfileScreen), findsOneWidget);
    semantics.dispose();
  });

  testWidgets('Android brings the profile back after ending the app', (tester) async {
    final app = await openResults(tester);
    await tester.tap(find.text('Shop 1'));
    await tester.pumpAndSettle();

    await restartFromSavedState(tester, app.container);

    expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.byType(ResultsScreen), findsOneWidget);
  });

  for (final (name, arguments) in [('no branch id', null), ('an empty one', ''), ('a number', 7)]) {
    testWidgets('a saved route with $name is not available, without asking the API', (
      tester,
    ) async {
      final app = await openResults(tester);
      final requestsBefore = app.adapter.requests.length;

      final navigator = tester.state<NavigatorState>(find.byType(Navigator).first);
      navigator.restorablePush(BranchProfileScreen.route, arguments: arguments);
      await tester.pumpAndSettle();

      expect(find.text('This listing is no longer available'), findsOneWidget);
      expect(app.adapter.requests, hasLength(requestsBefore));
      // The same frame as the profile's: Back in the app bar.
      expect(find.byType(BackButton), findsOneWidget);
    });
  }
}
