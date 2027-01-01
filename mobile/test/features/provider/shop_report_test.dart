import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/features/provider/hours/hours_screen.dart';
import 'package:itsnearby/features/provider/today/shop_report_rows.dart';
import 'package:itsnearby/features/provider/today/today_providers.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import '../../support/url_launcher.dart';
import 'today_test_support.dart';

const _path = '/v1/provider/reports';
const _answerPath = '$_path/report-1/response';

/// API-70.9's item, as the API sends it.
Map<String, Object?> _reportJson([Map<String, Object?> changes = const {}]) => {
  'id': 'report-1',
  'branchId': 'branch-1',
  'offer': null,
  'reason': 'WRONG_PHONE',
  'people': 2,
  'lastReportedOn': '2026-12-19',
  'answerBy': '2026-12-22T06:30:00Z',
  'currentPhone': '+919845012340',
  'version': 3,
  ...changes,
};

/// A line of several styles, as it is seen and not as it is read out.
Finder _line(String text) => find.byWidgetPredicate(
  (widget) => widget is RichText && widget.text.toPlainText(includeSemanticsLabels: false) == text,
);

/// SCR-WP-16 on the phone, the part R0 needs (ST-071 design §6, DEC-093): what customers say is
/// wrong, first in "Needs your attention", with the way to change it and two answers.
void main() {
  Future<TodayApp> openWith(
    WidgetTester tester,
    List<Map<String, Object?>> reports, {
    Object? Function()? answer,
    DateTime Function()? clock,
  }) => openToday(
    tester,
    clock: clock,
    answers: {
      _path: (_) => {'items': reports},
      _answerPath: (_) => answer == null ? const FakeResponse(204) : answer(),
    },
  );

  Future<void> show(WidgetTester tester, String text) async {
    await tester.dragUntilVisible(
      find.text(text),
      find.byType(ListView).last,
      const Offset(0, -80),
    );
    await tester.pumpAndSettle();
  }

  Future<void> tap(WidgetTester tester, String text) async {
    await show(tester, text);
    await tester.tap(find.text(text));
    await tester.pumpAndSettle();
  }

  testWidgets('says what, how many, where, since when, and by when to answer', (tester) async {
    final semantics = tester.ensureSemantics();
    final opened = mockUrlLauncher();
    final (:api, container: _) = await openWith(tester, [_reportJson()]);

    expect(api.requestsTo(_path).single.queryParameters, {'businessId': 'business-1'});
    await show(tester, 'Please answer by 22 Dec. After that our team looks at it.');
    expect(find.text('Needs your attention (1)', skipOffstage: false), findsOneWidget);
    expect(find.text('Customers say the phone number is wrong'), findsOneWidget);
    expect(find.text('Indiranagar · 2 people · 19 Dec'), findsOneWidget);
    expect(_line('Customers see: +91 98450 12340'), findsOneWidget);
    expect(find.bySemanticsLabel('Customers see: 9 8 4 5 0, 1 2 3 4 0'), findsOneWidget);
    expect(find.bySemanticsLabel('Change the phone number. Opens in your browser'), findsOneWidget);
    await tap(tester, 'Change the phone number');
    expect(opened, ['$webBaseUrl/provider/b/business-1/branches/branch-1#branch-contacts']);
    semantics.dispose();
  });

  testWidgets('counts one person as one, and says Today by the date in India', (tester) async {
    // 21 December has begun in India, and not yet in UTC.
    await openWith(tester, [
      _reportJson({'people': 1, 'lastReportedOn': '2026-12-21', 'currentPhone': '18001234'}),
    ], clock: () => DateTime.utc(2026, 12, 20, 19));

    await show(tester, 'Indiranagar · 1 person · Today');
    expect(find.text('A customer says the phone number is wrong'), findsOneWidget);
    expect(_line('Customers see: 18001234'), findsOneWidget);
  });

  for (final (reason, words, fix, right, page) in const [
    (
      'WRONG_LOCATION',
      'Customers say the address is wrong',
      'Change the address',
      'It is right',
      '/branches/branch-1#branch-location',
    ),
    (
      'WRONG_COVERAGE',
      'Customers say the area is wrong',
      'Change the area',
      'It is right',
      '/branches/branch-1#branch-area',
    ),
    (
      'PERMANENTLY_CLOSED',
      'Customers say this branch has closed for good',
      'Say that it has closed',
      'We are open',
      '/profile#operational-status',
    ),
    (
      'WRONG_PRICE',
      'Customers say the price is wrong',
      'Change the price',
      'It is right',
      '/branches/branch-1/catalog/offer-1',
    ),
    (
      'WRONG_STOCK',
      "Customers say you don't offer this",
      'Open this item',
      'We offer it',
      '/branches/branch-1/catalog/offer-1',
    ),
  ]) {
    testWidgets('$reason leads to where it is changed', (tester) async {
      final opened = mockUrlLauncher();
      final isAboutItem = page.contains('catalog');
      await openWith(tester, [
        _reportJson({
          'reason': reason,
          'currentPhone': null,
          'offer': isAboutItem ? {'id': 'offer-1', 'title': 'Ceiling fan'} : null,
        }),
      ]);

      await show(tester, right);
      expect(find.text(words), findsOneWidget);
      expect(
        find.text('${isAboutItem ? 'Ceiling fan, ' : ''}Indiranagar · 2 people · 19 Dec'),
        findsOneWidget,
      );
      expect(find.textContaining('Customers see:', findRichText: true), findsNothing);
      await tap(tester, fix);
      expect(opened, ['$webBaseUrl/provider/b/business-1$page']);
    });
  }

  testWidgets('the opening hours are changed in the app', (tester) async {
    await openWith(tester, [
      _reportJson({'reason': 'WRONG_HOURS', 'currentPhone': null}),
    ]);

    await show(tester, 'Change the opening hours');
    expect(find.text('Customers say the opening hours are wrong'), findsOneWidget);
    final row = find.byType(ShopReportRow);
    expect(find.descendant(of: row, matching: find.byIcon(Icons.open_in_new)), findsNothing);
    await tap(tester, 'Change the opening hours');
    expect(find.byType(HoursScreen), findsOneWidget);
  });

  testWidgets('only the first report has the amber button (UX-58)', (tester) async {
    await openWith(tester, [
      _reportJson(),
      _reportJson({'id': 'report-2', 'reason': 'WRONG_HOURS', 'currentPhone': null}),
    ]);

    expect(find.widgetWithText(FilledButton, 'Change the phone number'), findsOneWidget);
    await show(tester, 'Change the opening hours');
    expect(find.widgetWithText(OutlinedButton, 'Change the opening hours'), findsOneWidget);
  });

  testWidgets('says when our team has it too', (tester) async {
    await openWith(tester, [
      _reportJson({'answerBy': '2026-12-20T06:30:00Z'}),
    ]);
    await show(tester, 'Our team is looking at it. You can still answer.');
  });

  testWidgets('leaves out a fraud, a reason without words and a branch not in the list', (
    tester,
  ) async {
    await openWith(tester, [
      _reportJson({'reason': 'SUSPICIOUS_BEHAVIOR'}),
      _reportJson({'reason': 'WRONG_COLOUR'}),
      _reportJson({'branchId': 'another'}),
    ]);
    await show(tester, 'Nothing needs your attention.');
  });

  for (final (button, answer) in const [('I have fixed it', 'FIXED'), ('It is right', 'RIGHT')]) {
    testWidgets('takes the answer "$button", and the row goes', (tester) async {
      final reports = [_reportJson()];
      final (:api, container: _) = await openWith(tester, reports);
      api.answers[_answerPath] = (_) {
        reports.clear();
        return const FakeResponse(204);
      };
      await tap(tester, button);

      final sent = api.requestsTo(_answerPath).single;
      expect(sent.data, {'answer': answer});
      expect(sent.headers['If-Match'], '"3"');
      expect(find.text('Your answer is sent.'), findsOneWidget);
      expect(find.text('Customers say the phone number is wrong'), findsNothing);
    });
  }

  for (final refusal in [
    problem(500, 'internal'),
    problem(429, 'rate_limited'),
    problem(401, 'unauthenticated'),
  ]) {
    testWidgets("keeps the row when it wasn't sent: ${refusal.statusCode}", (tester) async {
      final (:api, container: _) = await openWith(tester, [_reportJson()], answer: () => refusal);
      await tap(tester, 'It is right');

      expect(find.text("Your answer wasn't sent. Try again."), findsOneWidget);
      expect(
        tester.widget<OutlinedButton>(find.widgetWithText(OutlinedButton, 'It is right')).onPressed,
        isNotNull,
      );
      expect(api.requestsTo(_path), hasLength(1));
    });
  }

  testWidgets('reads again when someone else settled it', (tester) async {
    final (:api, container: _) = await openWith(tester, [
      _reportJson(),
    ], answer: () => problem(422, 'invalid_state_transition'));
    await tap(tester, 'It is right');

    expect(find.text('This report is settled already.'), findsOneWidget);
    expect(api.requestsTo(_path), hasLength(2));
  });

  testWidgets('sends one answer at a time, and lets its row go meanwhile', (tester) async {
    final held = Completer<Object?>();
    final reports = [_reportJson()];
    final (:api, :container) = await openWith(tester, reports);
    api.answers[_answerPath] = (_) => held.future;
    await show(tester, 'It is right');
    await tester.tap(find.text('It is right'));
    await tester.pump();
    for (final button in tester.widgetList<OutlinedButton>(
      find.descendant(of: find.byType(ShopReportRow), matching: find.byType(OutlinedButton)),
    )) {
      expect(button.onPressed, isNull);
    }

    reports.clear();
    container.invalidate(shopReportsProvider);
    await tester.pumpAndSettle();
    expect(find.text('It is right'), findsNothing);
    held.complete(const FakeResponse(204));
    await tester.pumpAndSettle();
    expect(find.text('Your answer is sent.'), findsOneWidget);
  });

  testWidgets("says nothing of them when they can't be read", (tester) async {
    await openToday(tester, answers: {_path: (_) => problem(403, 'forbidden')});
    await show(tester, 'Nothing needs your attention.');
  });
}
