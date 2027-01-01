import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_colors.dart';
import 'package:itsnearby/core/look/brand_theme.dart';
import 'package:itsnearby/core/look/info_card.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:material_ui/material_ui.dart';

void main() {
  for (final brightness in Brightness.values) {
    testWidgets('a ${brightness.name} card that stands out has a ground and an edge of its own', (
      tester,
    ) async {
      late BrandColors colors;
      await tester.pumpWidget(
        MaterialApp(
          theme: brandTheme(brightness),
          home: Scaffold(
            body: Builder(
              builder: (context) {
                colors = BrandColors.of(context);
                return const Column(
                  children: [
                    InfoCard(children: [Text('plain')]),
                    InfoCard(tint: CardTint.attention, children: [Text('attention')]),
                    InfoCard(
                      tint: CardTint.bad,
                      children: [StateLabel('bad', tone: LabelTone.bad, isOnTint: true)],
                    ),
                  ],
                );
              },
            ),
          ),
        ),
      );

      Card cardOf(String text) =>
          tester.widget<Card>(find.ancestor(of: find.text(text), matching: find.byType(Card)));
      Color edgeOf(String text) => (cardOf(text).shape! as RoundedRectangleBorder).side.color;
      expect(cardOf('plain').color, isNull, reason: "the theme's");
      expect(cardOf('attention').color, colors.verifiedGround);
      expect(edgeOf('attention'), BrandColors.amber);
      expect(cardOf('bad').color, colors.badGround);
      expect(edgeOf('bad'), colors.bad);
      final label = tester.widget<DecoratedBox>(
        find.ancestor(of: find.text('bad'), matching: find.byType(DecoratedBox)).first,
      );
      expect((label.decoration as BoxDecoration).color, colors.card, reason: 'seen on its tint');
    });
  }
}
