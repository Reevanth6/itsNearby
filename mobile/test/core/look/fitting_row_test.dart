import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_theme.dart';
import 'package:itsnearby/core/look/fitting_row.dart';
import 'package:itsnearby/core/look/segments.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/app_fonts.dart';

// ST-097: controls side by side where their words fit, and never a word broken in two.

const _words = ['Available', 'Busy', 'Unavailable'];

/// [child] in the room a card has on a phone 360 dp wide.
Future<void> _pump(WidgetTester tester, Widget child, {double textScale = 1}) async {
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
  await tester.pumpWidget(
    MaterialApp(
      theme: brandTheme(Brightness.light),
      home: Scaffold(
        body: Align(
          alignment: Alignment.topLeft,
          child: SizedBox(width: 296, child: child),
        ),
      ),
    ),
  );
}

FittingRow _row({double spare = 0}) => FittingRow(
  style: brandTheme(Brightness.light).textTheme.labelLarge,
  spare: spare,
  items: [for (final word in _words) (words: word, besides: 8, child: Text(word))],
);

double _top(WidgetTester tester, String text) => tester.getTopLeft(find.text(text)).dy;

Set<double> _tops(WidgetTester tester) => {for (final word in _words) _top(tester, word)};

void main() {
  setUpAll(loadAppFonts);

  testWidgets('side by side, a longer word with more room', (tester) async {
    await _pump(tester, _row());

    expect(_tops(tester), hasLength(1));
    double widthOf(int index) => tester.getSize(find.byType(Expanded).at(index)).width;
    expect(widthOf(2), greaterThan(widthOf(1)));
  });

  testWidgets('one under the other with letters twice the size', (tester) async {
    await _pump(tester, _row(), textScale: 2);

    expect(_tops(tester), hasLength(3));
    expect(tester.takeException(), isNull);
  });

  testWidgets('the room kept for a mark counts', (tester) async {
    await _pump(tester, _row(spare: 200));

    expect(_tops(tester), hasLength(3));
  });

  group('Segments', () {
    late List<int> chosen;
    Segments<int> segments() => Segments(
      labels: {for (final (index, word) in _words.indexed) index: word},
      chosen: 0,
      onChosen: chosen.add,
    );

    setUp(() => chosen = []);

    testWidgets('parts of one frame, each 48 dp tall and read as one of a few', (tester) async {
      await _pump(tester, segments());

      expect(_tops(tester), hasLength(1));
      expect(find.byType(RadioListTile<int>), findsNothing);
      expect(
        tester.getSemantics(find.text('Available')),
        isSemantics(isChecked: true, isInMutuallyExclusiveGroup: true, hasTapAction: true),
      );
      expect(tester.getSemantics(find.text('Busy')), isSemantics(isChecked: false));
      expect(tester.getSize(find.byType(InkWell).first).height, 48);
      await tester.tap(find.text('Busy'));
      expect(chosen, [1]);
    });

    testWidgets('a list of radio buttons where the letters leave no room', (tester) async {
      await _pump(tester, segments(), textScale: 2);

      expect(find.byType(RadioListTile<int>), findsNWidgets(3));
      await tester.tap(find.text('Unavailable'));
      expect(chosen, [2]);
    });
  });
}
