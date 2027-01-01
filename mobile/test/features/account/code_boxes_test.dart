import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_colors.dart';
import 'package:itsnearby/core/look/brand_theme.dart';
import 'package:itsnearby/features/account/code_boxes.dart';
import 'package:material_ui/material_ui.dart';

/// The sign-in code's six boxes are one field (SCR-MC-18, ST-097): what is typed, pasted or filled
/// in by the phone shows in them, and a screen reader meets one field with a name.
void main() {
  late TextEditingController code;

  Future<void> pumpBoxes(WidgetTester tester, {bool isError = false}) async {
    code = TextEditingController();
    addTearDown(code.dispose);
    await tester.pumpWidget(
      MaterialApp(
        theme: brandTheme(Brightness.light),
        home: Scaffold(
          body: CodeBoxes(code: code, label: '6-digit code', onChanged: (_) {}, isError: isError),
        ),
      ),
    );
    await tester.pumpAndSettle();
  }

  List<Border> edges(WidgetTester tester) => [
    for (final box in tester.widgetList<Container>(
      find.descendant(of: find.byType(CodeBoxes), matching: find.byType(Container)),
    ))
      if (box.decoration case BoxDecoration(:final Border border)) border,
  ];

  List<String> digits(WidgetTester tester) => [
    for (final digit in tester.widgetList<Text>(
      find.descendant(of: find.byType(CodeBoxes), matching: find.byType(Text)),
    ))
      digit.data!,
  ];

  testWidgets('each digit stands in its box, and the next one has the dark edge', (tester) async {
    await pumpBoxes(tester);
    await tester.enterText(find.byType(TextField), '482');
    await tester.pump();

    expect(digits(tester), ['4', '8', '2', '', '', '']);
    expect([for (final edge in edges(tester)) edge.top.width], [1, 1, 1, 2, 1, 1]);
    expect(edges(tester)[3].top.color, BrandColors.light.ink);
  });

  testWidgets('a pasted code keeps its first six digits, whatever stands between', (tester) async {
    await pumpBoxes(tester);
    await tester.enterText(find.byType(TextField), '482 195-7');
    await tester.pump();

    expect(digits(tester).join(), '482195');
    expect([for (final edge in edges(tester)) edge.top.width], everyElement(1));
  });

  testWidgets('a tap on an earlier box goes on typing at the end', (tester) async {
    await pumpBoxes(tester);
    await tester.enterText(find.byType(TextField), '482');
    code.selection = const TextSelection.collapsed(offset: 0);

    await tester.tapAt(tester.getTopLeft(find.byType(CodeBoxes)) + const Offset(20, 28));
    await tester.pumpAndSettle();

    expect(code.selection, const TextSelection.collapsed(offset: 3));
  });

  testWidgets('the field draws no edge or ground of its own around the six', (tester) async {
    await pumpBoxes(tester);

    final field = tester.widget<InputDecorator>(find.byType(InputDecorator));
    expect(field.isFocused, isTrue);
    expect(field.decoration.focusedBorder, InputBorder.none);
    expect(field.decoration.enabledBorder, InputBorder.none);
    expect(field.decoration.filled, isFalse);
  });

  testWidgets('a wrong code has red edges', (tester) async {
    await pumpBoxes(tester, isError: true);

    expect([for (final edge in edges(tester)) edge.top.color], everyElement(BrandColors.light.bad));
  });

  testWidgets('a screen reader meets one field, at least 48 dp high (NFR-11.1)', (tester) async {
    final handle = tester.ensureSemantics();
    await pumpBoxes(tester);
    await tester.enterText(find.byType(TextField), '482');
    await tester.pump();

    final field = tester.getSemantics(find.byType(EditableText));
    expect(field.label, '6-digit code');
    expect(field.value, '482');
    expect(field.rect.height, greaterThanOrEqualTo(48));
    expect(find.bySemanticsLabel('4'), findsNothing);
    handle.dispose();
  });
}
