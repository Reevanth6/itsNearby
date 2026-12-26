import 'dart:async';

import 'package:dio/dio.dart' show DioException;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';
import '../../support/url_launcher.dart';

const _path = '/v1/reports';

/// SCR-MC-11 on Android (ST-071 design §1, DEC-093): the link on a shop's page, two taps, words
/// where they are needed, and what happens next, told truthfully.
void main() {
  final now = DateTime.utc(2026, 12, 26, 6);
  late FakeIdentityApi api;

  /// Taps [text] once all of it is on the screen: a list builds lazily.
  Future<void> tap(WidgetTester tester, String text) async {
    final target = find.text(text);
    await tester.dragUntilVisible(target, find.byType(ListView).last, const Offset(0, -80));
    await tester.ensureVisible(target);
    await tester.pumpAndSettle();
    await tester.tap(target);
    await tester.pumpAndSettle();
  }

  /// Opens a shop's page, as [changes] make it, and its report.
  Future<void> openReport(WidgetTester tester, {Map<String, Object?> changes = const {}}) async {
    FlutterSecureStorage.setMockInitialValues({});
    api = FakeIdentityApi(() => now);
    api.answers['/v1/branches/$branchId'] = (_) => branchAnswer(changes: changes);
    api.answers[_path] = (_) => const FakeResponse(202, {'isShopAsked': true});
    final container = testContainer(api.adapter, clock: () => now);
    addTearDown(container.dispose);
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: const MaterialApp(
          supportedLocales: AppLocalizations.supportedLocales,
          localizationsDelegates: AppLocalizations.localizationsDelegates,
          home: BranchProfileScreen(branchId: branchId),
        ),
      ),
    );
    await tester.pumpAndSettle();
    await tap(tester, 'Report wrong info');
  }

  Object? sentBody() => api.requestsTo(_path).single.data;

  testWidgets('is chosen and sent, and says that the shop is asked', (tester) async {
    await openReport(tester);
    expect(find.text('What is wrong?'), findsOneWidget);
    expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);

    await tap(tester, 'The phone number');
    expect(find.text('Only the shop’s number, not yours.'), findsOneWidget);
    expect(
      find.text('The shop is told what is wrong, and never who said it.', skipOffstage: false),
      findsOneWidget,
    );
    await tester.enterText(find.byType(TextField), ' 98450 12345 ');
    await tap(tester, 'Send report');

    expect(sentBody(), {'branchId': branchId, 'reason': 'WRONG_PHONE', 'details': '98450 12345'});
    expect(find.text('Thank you'), findsOneWidget);
    expect(find.text('We asked the shop to check its phone number.'), findsOneWidget);
    expect(find.textContaining('our team looks at it. We can’t write back'), findsOneWidget);
    await tap(tester, 'Back to Sri Ganesh Electricals');
    expect(find.byType(BranchProfileScreen), findsOneWidget);
    expect(find.text('Thank you'), findsNothing);
  });

  testWidgets('needs a choice, and words for a fraud, which only staff hear of', (tester) async {
    await openReport(tester);
    await tap(tester, 'Send report');
    expect(find.text('Choose what is wrong.'), findsOneWidget);

    api.answers[_path] = (_) => const FakeResponse(202, {'isShopAsked': false});
    await tap(tester, 'This may be a fraud');
    expect(find.text('Choose what is wrong.'), findsNothing);
    await tap(tester, 'Send report');
    expect(find.text('Say what happened, in 10 to 500 characters.'), findsOneWidget);
    expect(tester.widget<TextField>(find.byType(TextField)).focusNode!.hasFocus, isTrue);
    expect(api.requestsTo(_path), isEmpty);
    expect(
      find.text('Only our team reads this. The shop isn’t told.', skipOffstage: false),
      findsOneWidget,
    );

    await tester.enterText(find.byType(TextField), 'They took money and never came.');
    await tap(tester, 'Send report');
    expect(find.text('Our team looks at it.'), findsOneWidget);
    expect(find.textContaining('The shop isn’t told.'), findsOneWidget);
  });

  testWidgets('never says that a shop is asked about a fraud, whatever the answer says', (
    tester,
  ) async {
    await openReport(tester);
    await tap(tester, 'This may be a fraud');
    await tester.enterText(find.byType(TextField), 'They took money and never came.');
    await tap(tester, 'Send report');

    expect(find.text('Our team looks at it.'), findsOneWidget);
  });

  testWidgets('keeps the words when another choice is made', (tester) async {
    await openReport(tester);
    await tap(tester, 'The opening hours');
    await tester.enterText(find.byType(TextField), 'Shut on Sunday');
    await tap(tester, 'Something else');

    expect(find.text('Shut on Sunday'), findsOneWidget);
    expect(find.text('What happened?'), findsOneWidget);
  });

  testWidgets("doesn't say that the shop is told when nobody can answer for it", (tester) async {
    await openReport(tester, changes: const {'managementStatus': 'UNMANAGED'});
    api.answers[_path] = (_) => const FakeResponse(202, {'isShopAsked': false});
    await tap(tester, 'It has closed for good');
    expect(find.text('Anything that helps us? (optional)'), findsOneWidget);
    expect(
      find.text('Only our team reads this. The shop isn’t told.', skipOffstage: false),
      findsOneWidget,
    );
  });

  for (final (reason, isStay, asked) in const [
    ('The area it serves', false, 'We asked the shop to check its area.'),
    ('The area it is in', true, 'We asked the shop to check its area.'),
    ('The opening hours', false, 'We asked the shop to check its opening hours.'),
    ('It has closed for good', false, 'We asked the shop if it has closed.'),
  ]) {
    testWidgets('$reason, of a business that shows its area: $asked', (tester) async {
      await openReport(
        tester,
        changes: {...serviceAreaChanges, 'isStay': isStay, 'businessName': 'Ganesh Group'},
      );
      expect(find.text('Ganesh Group – Sri Ganesh Electricals'), findsOneWidget);
      await tap(tester, reason);
      await tap(tester, 'Send report');
      expect(find.text(asked), findsOneWidget);
    });
  }

  testWidgets('the address, of a shop', (tester) async {
    await openReport(tester);
    await tap(tester, 'The address');
    await tap(tester, 'Send report');
    expect(find.text('We asked the shop to check its address.'), findsOneWidget);
  });

  for (final (answer, words) in [
    (problem(404, 'not_found'), 'no longer listed'),
    (problem(429, 'rate_limited'), 'try again tomorrow'),
    (problem(500, 'internal'), 'Something went wrong'),
  ]) {
    testWidgets('keeps what was written when it was refused: $words', (tester) async {
      await openReport(tester);
      api.answers[_path] = (_) => answer;
      await tap(tester, 'The phone number');
      await tester.enterText(find.byType(TextField), '98450 12345');
      await tap(tester, 'Send report');

      expect(find.textContaining(words, skipOffstage: false), findsOneWidget);
      expect(find.text('98450 12345', skipOffstage: false), findsOneWidget);
    });
  }

  testWidgets('says that there is no connection', (tester) async {
    await openReport(tester);
    api.answers[_path] = (request) =>
        throw DioException.connectionError(requestOptions: request, reason: 'offline');
    await tap(tester, 'The phone number');
    await tap(tester, 'Send report');

    expect(find.textContaining('Check your connection', skipOffstage: false), findsOneWidget);
  });

  testWidgets('is sent once while it is on its way, and leaving then is safe', (tester) async {
    await openReport(tester);
    final held = Completer<Object?>();
    api.answers[_path] = (_) => held.future;
    await tap(tester, 'The phone number');
    await tap(tester, 'Send report');
    expect(
      tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Send report')).onPressed,
      isNull,
    );

    await tap(tester, 'Cancel');
    held.complete(const FakeResponse(202, {'isShopAsked': true}));
    await tester.pumpAndSettle();
    expect(api.requestsTo(_path), hasLength(1));
    expect(find.byType(BranchProfileScreen), findsOneWidget);
  });

  testWidgets('a complaint about oneself has a form of its own, on the web', (tester) async {
    final opened = mockUrlLauncher();
    await openReport(tester);
    await tap(tester, 'Use the complaint form');
    expect(opened, ['$webBaseUrl/en/grievance']);
  });
}
