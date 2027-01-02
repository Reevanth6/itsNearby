import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_theme.dart';
import 'package:itsnearby/features/provider/common/action_foot_bar.dart';
import 'package:itsnearby/features/provider/common/place_line.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

Future<void> _pump(WidgetTester tester, {required Widget foot, Widget? body}) => tester.pumpWidget(
  MaterialApp(
    theme: brandTheme(Brightness.light),
    localizationsDelegates: AppLocalizations.localizationsDelegates,
    home: Scaffold(body: body, bottomNavigationBar: foot),
  ),
);

double _top(WidgetTester tester, String text) => tester.getTopLeft(find.text(text)).dy;

void main() {
  testWidgets('how it went stands above the button and is announced, why it is off under it', (
    tester,
  ) async {
    await _pump(
      tester,
      foot: const ActionFootBar(
        label: 'Save',
        onPressed: null,
        result: 'Not saved.',
        note: 'A file is on its way.',
      ),
    );

    expect(_top(tester, 'Not saved.'), lessThan(_top(tester, 'Save')));
    expect(tester.getSemantics(find.text('Not saved.')), isSemantics(isLiveRegion: true));
    expect(_top(tester, 'A file is on its way.'), greaterThan(_top(tester, 'Save')));
    expect(tester.getSize(find.byType(FilledButton)).height, greaterThanOrEqualTo(48));
  });

  testWidgets('offline, the connection is the reason told', (tester) async {
    await _pump(
      tester,
      foot: const ActionFootBar(
        label: 'Save',
        onPressed: null,
        isOffline: true,
        note: 'A file is on its way.',
      ),
    );

    expect(find.text('Needs a connection'), findsOneWidget);
    expect(find.text('A file is on its way.'), findsNothing);
  });

  testWidgets('a button that opens the web has an icon, and says so to TalkBack', (tester) async {
    var taps = 0;
    await _pump(
      tester,
      foot: ActionFootBar(
        label: 'Finish on web',
        icon: Icons.open_in_new,
        spoken: 'Finish on web. Opens in your browser',
        onPressed: () => taps += 1,
      ),
    );

    expect(find.byIcon(Icons.open_in_new), findsOneWidget);
    expect(find.bySemanticsLabel('Finish on web. Opens in your browser'), findsOneWidget);
    await tester.tap(find.text('Finish on web'));
    expect(taps, 1);
  });

  for (final (screen, keyboard, isLifted) in [
    (const Size(360, 640), 300.0, true),
    // On its side a phone has no room for the page's field as well.
    (const Size(640, 360), 200.0, false),
  ]) {
    testWidgets(
      'BUG-112: with the keyboard open on $screen the button is ${isLifted ? '' : 'not '}above it',
      (tester) async {
        tester.view
          ..physicalSize = screen
          ..devicePixelRatio = 1;
        addTearDown(tester.view.reset);
        await _pump(
          tester,
          foot: ActionFootBar(label: 'Save', onPressed: () {}),
          body: const SizedBox.expand(key: Key('page')),
        );
        final closed = tester.getBottomLeft(find.byType(FilledButton)).dy;

        tester.view.viewInsets = FakeViewPadding(bottom: keyboard);
        await tester.pump();

        final bottom = tester.getBottomLeft(find.byType(FilledButton)).dy;
        expect(bottom, isLifted ? closed - keyboard : closed);
        expect(tester.getSize(find.byKey(const Key('page'))).height, greaterThan(120));
      },
    );
  }

  testWidgets('a place is its branch and business, or one name when they are the same', (
    tester,
  ) async {
    await _pump(
      tester,
      foot: const SizedBox(),
      body: const Column(
        children: [
          PlaceLine(branchName: 'Jayanagar', businessName: 'Ravi Stores'),
          PlaceLine(branchName: 'Asha Clinic', businessName: 'Asha Clinic'),
        ],
      ),
    );

    expect(find.text('Jayanagar · Ravi Stores'), findsOneWidget);
    expect(find.text('Asha Clinic'), findsOneWidget);
  });
}
