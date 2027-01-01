import 'package:flutter/semantics.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/labelled_field.dart';
import 'package:material_ui/material_ui.dart';

/// The labels a screen reader comes to, in the tree's order.
List<String> _spoken(WidgetTester tester) {
  final labels = <String>[];
  bool visit(SemanticsNode node) {
    if (node.label.isNotEmpty) labels.add(node.label);
    node.visitChildren(visit);
    return true;
  }

  visit(tester.getSemantics(find.byType(Scaffold)));
  return labels;
}

void main() {
  testWidgets("a field's name is read once, at the field, before its hint", (tester) async {
    await tester.pumpWidget(
      const MaterialApp(
        home: Scaffold(
          body: LabelledField(
            label: 'Your reply',
            child: TextField(decoration: InputDecoration(helperText: 'Up to 1000 characters.')),
          ),
        ),
      ),
    );

    expect('Your reply'.allMatches(_spoken(tester).join('|')), hasLength(1));
    final field = tester.getSemantics(find.byType(EditableText));
    expect(field, isSemantics(isTextField: true));
    expect(field.label, startsWith('Your reply'));
  });
}
