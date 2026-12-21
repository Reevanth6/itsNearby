import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/hours/hours_sections.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'hours_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// The checks before saving SCR-MP-04's weekly hours, and the API's refusals of ranges (ST-054
// m2b; UX SCR-MP-04 Hours; PO AC-m2.5).

final _opening = intervalJson(1, '09:00', '13:00');

/// Monday's first range now opens at the next pick.
Future<void> _editMonday(WidgetTester tester) => tapIn(tester, 1, find.textContaining('Opens'));

void main() {
  group('checks before saving (UX SCR-MP-04, AC-m2.5)', () {
    testWidgets(
      'Save with problems sends nothing: a summary takes focus, each error under its range',
      (tester) async {
        final picks = FakeTimePicks()..add(12);
        final (:api, container: _) = await openHours(
          tester,
          regularHours: [_opening, intervalJson(7, '22:00', '02:00')],
          picks: picks,
        );
        await tapIn(tester, 1, find.widgetWithText(TextButton, 'Add hours for Monday'));
        await tapIn(tester, 2, find.text('Open 24 hours'));
        await tapIn(tester, 1, find.textContaining('Opens'), isLast: true);

        await save(tester);

        expect(api.requestsTo(hoursPath()), isEmpty);
        expect(find.text("Your changes weren't saved. Fix 1 field:"), findsOneWidget);
        expect(find.text('Enter both an opening and a closing time.'), findsOneWidget);
        final focused = FocusManager.instance.primaryFocus?.context;
        expect(focused?.findAncestorWidgetOfExactType<HoursErrorSummary>(), isNotNull);
      },
    );

    testWidgets('an overlap names the other range, with its day when it is another one', (
      tester,
    ) async {
      final picks = FakeTimePicks()
        ..add(12)
        ..add(15);
      await openHours(
        tester,
        regularHours: [
          intervalJson(1, '01:00', '06:00'),
          _opening,
          intervalJson(7, '22:00', '02:00'),
        ],
        picks: picks,
      );
      await tapIn(tester, 1, find.widgetWithText(TextButton, 'Add hours for Monday'));
      await tapIn(tester, 1, find.textContaining('Opens'), isLast: true);
      await tapIn(tester, 1, find.textContaining('Closes'), isLast: true);

      await save(tester);

      expect(find.text("Your changes weren't saved. Fix 2 fields:"), findsOneWidget);
      expect(find.text(clock('This overlaps 9:00 AM–1:00 PM.')), findsOneWidget);
      expect(find.text(clock('This overlaps Monday 1:00 AM–6:00 AM.')), findsOneWidget);
      expect(
        find.bySemanticsLabel(
          RegExp('Monday, time range 3: .* – .*: ${RegExp.escape(clock('This overlaps 9:00 AM'))}'),
        ),
        findsOneWidget,
        reason: "the range's semantics include its error",
      );
    });

    testWidgets("a summary link scrolls to its range; fixing it clears the error as it's fixed", (
      tester,
    ) async {
      final picks = FakeTimePicks()..add(10, 30);
      await openHours(tester, regularHours: [intervalJson(7, '10:00', '10:30')], picks: picks);
      await tapIn(tester, 7, find.textContaining('Opens'));
      await save(tester);
      expect(find.text("Opening and closing times can't be the same."), findsOneWidget);

      await tester.tap(find.text('Opening hours: Sunday, time range 1'));
      await tester.pumpAndSettle();
      expect(tester.getRect(dayCard(7)).top, lessThan(600), reason: 'scrolled into view');

      await tapIn(tester, 7, find.widgetWithText(FilterChip, 'Midnight'));
      expect(find.text("Opening and closing times can't be the same."), findsNothing);
      expect(find.textContaining("Your changes weren't saved"), findsNothing);
    });

    testWidgets('an all-day day that overlaps the night before says so under its choice', (
      tester,
    ) async {
      await openHours(tester, regularHours: [intervalJson(1, '21:00', '02:00')]);
      await tapIn(tester, 2, find.text('Open 24 hours'));

      await save(tester);

      expect(inDay(2, find.text(clock('This overlaps Monday 9:00 PM–2:00 AM.'))), findsOneWidget);
    });

    testWidgets('a summary for a screen gone in the next frame does nothing', (tester) async {
      await openHours(tester, regularHours: [_opening]);
      // A range with no times: a problem, so Save shows the summary after this frame.
      await tapIn(tester, 1, find.widgetWithText(TextButton, 'Add hours for Monday'));

      await tester.tap(find.widgetWithText(FilledButton, 'Save'));
      // The next frame unmounts the screen before the summary's callback runs.
      await tester.pumpWidget(const SizedBox());

      expect(find.byType(HoursErrorSummary), findsNothing);
      expect(tester.takeException(), isNull);
    });

    testWidgets("the API's refusals of ranges say Check this field; an edit clears them", (
      tester,
    ) async {
      final picks = FakeTimePicks()..add(10);
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [_opening, intervalJson(2, '09:00', '13:00')],
        picks: picks,
        answers: {
          hoursPath(): (_) => const FakeResponse(400, {
            'code': 'validation_failed',
            'errors': [
              {'field': 'regular[1]', 'code': 'invalid_time'},
            ],
          }),
        },
      );
      await tapIn(tester, 3, find.text('Open 24 hours'));

      await save(tester);

      expect(api.requestsTo(hoursPath()), hasLength(1));
      expect(inDay(2, find.text('Check this field.')), findsOneWidget);
      expect(find.text("Your changes weren't saved. Fix 1 field:"), findsOneWidget);
      expect(inDay(3, find.text('Open 24 hours')), findsOneWidget, reason: 'the input is kept');

      await _editMonday(tester);
      expect(find.text('Check this field.'), findsNothing);
    });
  });
}
