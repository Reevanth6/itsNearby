import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/segments.dart';
import 'package:itsnearby/features/provider/hours/day_section.dart';
import 'package:itsnearby/features/provider/hours/hours_draft.dart';
import 'package:itsnearby/features/provider/hours/hours_screen.dart';
import 'package:itsnearby/features/provider/hours/time_buttons.dart';
import 'package:material_ui/material_ui.dart';

import 'hours_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-04's weekly hours editor (ST-054 m2b; UX SCR-MP-04 Hours, M6; PO AC-m2.5).

void main() {
  testWidgets('Today opens it for the branch: opening hours, each day a card, every day closed', (
    tester,
  ) async {
    await openHours(tester);

    expect(
      find.text('Indiranagar · Ravi Stores'),
      findsOneWidget,
      reason: 'the branch is named (UX M2)',
    );
    expect(find.text('Opening hours'), findsOneWidget);
    expect(find.text('Emergency service hours'), findsOneWidget, reason: 'only the switch');
    expect(find.byType(Segments<DayChoice>), findsNWidgets(7));
    expect(dayCard(1), findsOneWidget);
    expect(dayCard(7), findsOneWidget);
    expect(inDay(1, find.text('Monday')), findsOneWidget);
    expect(inDay(7, find.text('Sunday')), findsOneWidget);
    expect(isSaveOn(tester), isFalse, reason: 'nothing to save yet');
  });

  testWidgets('a read shows each day as it is: closed, open all day or its ranges', (tester) async {
    await openHours(
      tester,
      regularHours: [
        intervalJson(1, '00:00', '24:00'),
        intervalJson(2, '09:00', '13:00'),
        intervalJson(2, '21:00', '02:00'),
        intervalJson(3, '18:00', '24:00', kind: 'SERVICE'),
      ],
    );

    expect(find.text('Service hours'), findsOneWidget);
    expect(inDay(2, find.text(clock('Opens 9:00 AM'))), findsOneWidget);
    expect(inDay(2, find.text(clock('Closes 1:00 PM'))), findsOneWidget);
    expect(
      inDay(2, find.text(clock('9:00 PM – 2:00 AM (next day)'))),
      findsOneWidget,
      reason: 'UX M6: an overnight range is echoed',
    );
    expect(
      inDay(2, find.text(clock('9:00 AM – 1:00 PM'))),
      findsNothing,
      reason: 'a same-day range needs no echo',
    );
    expect(
      inDay(3, find.text('Closes Midnight'), section: 1),
      findsOneWidget,
      reason: '24:00 is Midnight',
    );
    expect(
      find.bySemanticsLabel(clock('Tuesday, time range 2: 9:00 PM – 2:00 AM (next day)')),
      findsOneWidget,
      reason: 'TalkBack reads the range as one',
    );
  });

  testWidgets('Set times: Opens and Closes pick the times, and a save sends them (AC-m2.5)', (
    tester,
  ) async {
    final picks = FakeTimePicks()
      ..add(21)
      ..add(2, 30);
    final (:api, container: _) = await openHours(tester, picks: picks);

    await setTimes(tester, 1);

    expect(picks.initials, const [
      TimeOfDay(hour: 9, minute: 0),
      TimeOfDay(hour: 9, minute: 0),
    ], reason: 'a range with no time yet opens the picker at 9:00');
    expect(inDay(1, find.text(clock('9:00 PM – 2:30 AM (next day)'))), findsOneWidget);
    await save(tester);
    expect(api.requestsTo(hoursPath()).single.data, {
      'regular': [intervalJson(1, '21:00', '02:30')],
    });
    expect(api.requestsTo(hoursPath()).single.headers['If-Match'], '"3"');
  });

  testWidgets('a picker opens at the time the range has; a cancelled pick changes nothing', (
    tester,
  ) async {
    final picks = FakeTimePicks()..add(10);
    await openHours(tester, picks: picks, regularHours: [intervalJson(1, '08:15', '24:00')]);

    await tapIn(tester, 1, find.textContaining('Opens'));
    await tapIn(tester, 1, find.textContaining('Closes'));

    expect(picks.initials, const [
      TimeOfDay(hour: 8, minute: 15),
      TimeOfDay(hour: 9, minute: 0),
    ], reason: 'Midnight has no time on the picker');
    expect(inDay(1, find.text(clock('Opens 10:00 AM'))), findsOneWidget);
    expect(inDay(1, find.text('Closes Midnight')), findsOneWidget, reason: 'the cancel kept it');
  });

  testWidgets("the app's picker is showTimePicker", (tester) async {
    await openHours(tester, usesRealPicker: true);
    await tapIn(tester, 1, find.text('Set times'));

    await tapIn(tester, 1, find.textContaining('Opens'));
    expect(find.byType(TimePickerDialog), findsOneWidget);
    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();

    expect(inDay(1, find.text(clock('Opens 9:00 AM'))), findsOneWidget);
  });

  testWidgets('"Open until midnight" closes at 24:00; picking a time takes it back (UX M6)', (
    tester,
  ) async {
    final picks = FakeTimePicks()
      ..add(18)
      ..add(22);
    final (:api, container: _) = await openHours(tester, picks: picks);
    await tapIn(tester, 1, find.text('Set times'));
    await tapIn(tester, 1, find.textContaining('Opens'));

    await tapIn(tester, 1, find.text('Open until midnight'));
    expect(inDay(1, find.text('Closes Midnight')), findsOneWidget);
    await save(tester);
    expect(api.requestsTo(hoursPath()).single.data, {
      'regular': [intervalJson(1, '18:00', '24:00')],
    });

    expect(inDay(1, find.text('Open until midnight')), findsNothing, reason: 'it is');
    await tapIn(tester, 1, find.text('Closes Midnight'));
    expect(inDay(1, find.text(clock('Closes 10:00 PM'))), findsOneWidget);
    expect(inDay(1, find.text('Open until midnight')), findsOneWidget);
  });

  testWidgets('up to 3 ranges a day: then Add is gone and says why; Remove takes one away', (
    tester,
  ) async {
    await openHours(
      tester,
      regularHours: [intervalJson(1, '06:00', '08:00'), intervalJson(1, '10:00', '12:00')],
    );
    // The only one: Monday is in one section.
    final add = find.text('+ Add hours');

    expect(find.text('Up to 3 time ranges a day'), findsNothing);
    await tapIn(tester, 1, add);
    expect(inDay(1, find.byType(TimeButtons)), findsNWidgets(3));
    expect(add, findsNothing);
    expect(inDay(1, find.text('Up to 3 time ranges a day')), findsOneWidget);

    await tapIn(tester, 1, find.byTooltip(clock('Remove Monday 6:00 AM–8:00 AM')));
    expect(inDay(1, find.byType(TimeButtons)), findsNWidgets(2));
    expect(add, findsOneWidget);
    expect(inDay(1, find.text(clock('Opens 10:00 AM'))), findsOneWidget);
  });

  testWidgets(
    'a day with one range is closed with Closed, not Remove; Open 24 hours saves 00:00–24:00',
    (tester) async {
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [intervalJson(1, '06:00', '08:00')],
      );

      expect(inDay(1, find.byIcon(Icons.delete_outline)), findsNothing);
      await tapIn(tester, 1, find.text('Closed'));
      expect(inDay(1, find.byType(TimeButtons)), findsNothing);
      await tapIn(tester, 2, find.text('Open 24 hours'));
      await save(tester);

      expect(api.requestsTo(hoursPath()).single.data, {
        'regular': [intervalJson(2, '00:00', '24:00')],
      });
    },
  );

  testWidgets("copying Monday's hours: Copied to {days}, and Undo puts the days back", (
    tester,
  ) async {
    await openHours(
      tester,
      regularHours: [intervalJson(1, '09:00', '13:00'), intervalJson(6, '10:00', '12:00')],
    );

    await tester.tap(find.text('Copy Monday to Tue–Fri'));
    await tester.pumpAndSettle();
    expect(find.text('Copied to Tuesday–Friday'), findsOneWidget);
    for (final day in [2, 3, 4, 5]) {
      expect(inDay(day, find.text(clock('Opens 9:00 AM'))), findsOneWidget);
    }
    expect(inDay(6, find.text(clock('Opens 10:00 AM'))), findsOneWidget, reason: 'not Saturday');
    final snackBar = tester.widget<SnackBar>(find.byType(SnackBar));
    expect(snackBar.duration, const Duration(seconds: 10), reason: 'UX N6');

    await tester.tap(find.text('Undo'));
    await tester.pumpAndSettle();
    expect(inDay(2, find.byType(TimeButtons)), findsNothing);
    expect(isSaveOn(tester), isFalse, reason: 'back to what was read');

    await tester.tap(find.text('Copy to every day'));
    await tester.pumpAndSettle();
    expect(
      find.text('Copied to Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday'),
      findsOneWidget,
    );
    expect(inDay(7, find.text(clock('Opens 9:00 AM'))), findsOneWidget);
  });

  testWidgets("a copy's Undo goes with the screen: none is left on Today (architect review)", (
    tester,
  ) async {
    await openHours(tester, regularHours: [intervalJson(1, '09:00', '13:00')]);
    await tester.tap(find.text('Copy to every day'));
    await tester.pumpAndSettle();
    expect(find.text('Undo'), findsOneWidget);

    await tester.pageBack();
    await tester.pumpAndSettle();
    await tester.tap(find.text('Leave'));
    await tester.pumpAndSettle();

    expect(find.byType(HoursScreen), findsNothing);
    expect(find.text('Undo'), findsNothing);
    expect(tester.takeException(), isNull);
  });

  testWidgets('with nothing edited, Back also takes the Undo away', (tester) async {
    await openHours(tester);
    // Monday is closed like every day: the copy changes nothing, and still offers Undo.
    await tester.tap(find.text('Copy to every day'));
    await tester.pumpAndSettle();
    expect(find.text('Undo'), findsOneWidget);
    expect(isSaveOn(tester), isFalse, reason: 'nothing edited: Back pops at once');

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(find.byType(HoursScreen), findsNothing);
    expect(find.text('Undo'), findsNothing);
  });

  testWidgets('a second copy replaces the first Undo: one at a time', (tester) async {
    await openHours(tester, regularHours: [intervalJson(1, '09:00', '13:00')]);

    await tester.tap(find.text('Copy Monday to Tue–Fri'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Copy to every day'));
    await tester.pumpAndSettle();
    expect(find.text('Copied to Tuesday–Friday'), findsNothing);
    await tester.tap(find.text('Undo'));
    await tester.pumpAndSettle();

    expect(isSaveOn(tester), isTrue, reason: "Tuesday–Friday's copy is kept");
    expect(find.text('Undo'), findsNothing, reason: 'no older Undo queued behind it');
  });

  testWidgets('a route removed without a pop takes its Undo with it', (tester) async {
    await openHours(tester, regularHours: [intervalJson(1, '09:00', '13:00')]);
    await tester.tap(find.text('Copy to every day'));
    await tester.pumpAndSettle();

    tester
        .state<NavigatorState>(find.byType(Navigator).last)
        .pushAndRemoveUntil(
          MaterialPageRoute<void>(builder: (_) => const Scaffold(body: Text('elsewhere'))),
          (_) => false,
        );
    await tester.pumpAndSettle();
    expect(find.byType(HoursScreen), findsNothing);
    expect(find.text('elsewhere'), findsOneWidget);
    expect(find.text('Undo'), findsNothing);
  });

  testWidgets('at 200 % text the choice is a list of radio buttons (UX SCR-MP-04)', (tester) async {
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await openHours(tester);

    expect(inDay(1, find.byType(RadioListTile<DayChoice>)), findsNWidgets(3));
    expect(inDay(1, find.text('Open 24 hours')), findsOneWidget);
    await tapIn(tester, 1, find.text('Open 24 hours'));

    expect(isSaveOn(tester), isTrue);
  });

  testWidgets('the emergency switch adds a closed section, and off removes it', (tester) async {
    await openHours(tester);

    await tester.ensureVisible(find.byType(SwitchListTile));
    await tester.tap(find.byType(SwitchListTile));
    await tester.pumpAndSettle();

    expect(
      find.text('Shown to customers as “Emergency service”, separately from your opening hours.'),
      findsOneWidget,
    );
    expect(dayCard(7, section: 1), findsOneWidget);
    expect(isSaveOn(tester), isFalse, reason: 'a closed week saves the same as none');

    await tester.ensureVisible(find.byType(SwitchListTile));
    await tester.tap(find.byType(SwitchListTile));
    await tester.pumpAndSettle();
    expect(
      find.text('Shown to customers as “Emergency service”, separately from your opening hours.'),
      findsNothing,
    );
    expect(find.byType(DaySection), findsNWidgets(7));
  });
}
