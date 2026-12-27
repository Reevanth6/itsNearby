import 'dart:io';
import 'dart:math' as math;

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_colors.dart';
import 'package:itsnearby/core/look/brand_theme.dart';
import 'package:material_ui/material_ui.dart';

// ST-097 design §1 and §2: the look's colours are measured, not judged by eye, and its letters are
// those the app carries.

/// WCAG 2.1's contrast of two opaque colours.
double contrastOf(Color one, Color other) {
  final light = math.max(one.computeLuminance(), other.computeLuminance());
  final dark = math.min(one.computeLuminance(), other.computeLuminance());
  return (light + 0.05) / (dark + 0.05);
}

void main() {
  for (final (name, colors) in [('light', BrandColors.light), ('dark', BrandColors.dark)]) {
    test('$name: every text is at least 4.5:1 on its ground (NFR-11, WCAG 1.4.3)', () {
      final pairs = {
        'ink on a card': (colors.ink, colors.card),
        'ink on the page': (colors.ink, colors.canvas),
        'ink on a quiet block': (colors.ink, colors.sunken),
        'ink on the tint': (colors.ink, colors.tile),
        'a hint on a card': (colors.mutedInk, colors.card),
        'a hint on the page': (colors.mutedInk, colors.canvas),
        'a hint on a quiet block': (colors.mutedInk, colors.sunken),
        'verified': (colors.verified, colors.verifiedGround),
        'good': (colors.good, colors.goodGround),
        'careful': (colors.careful, colors.carefulGround),
        'guests': (colors.guests, colors.guestsGround),
        'bad': (colors.bad, colors.badGround),
        'an error on a card': (colors.bad, colors.card),
        'an error on the page': (colors.bad, colors.canvas),
        'a main button': (BrandColors.onAmber, BrandColors.amber),
      };
      for (final MapEntry(key: what, value: (text, ground)) in pairs.entries) {
        expect(contrastOf(text, ground), greaterThanOrEqualTo(4.5), reason: what);
      }
    });

    test('$name: a control’s edge is at least 3:1 on what it stands on (WCAG 1.4.11)', () {
      for (final ground in [colors.card, colors.canvas]) {
        expect(contrastOf(colors.edge, ground), greaterThanOrEqualTo(3));
      }
    });
  }

  for (final brightness in Brightness.values) {
    group('the ${brightness.name} theme', () {
      final theme = brandTheme(brightness);
      final colors = BrandColors.forBrightness(brightness);

      /// The styles of the theme and of the controls that have their own.
      final styles = [
        for (final style in [
          theme.textTheme.headlineSmall,
          theme.textTheme.titleLarge,
          theme.textTheme.titleMedium,
          theme.textTheme.titleSmall,
          theme.textTheme.bodyLarge,
          theme.textTheme.bodyMedium,
          theme.textTheme.bodySmall,
          theme.textTheme.labelLarge,
          theme.textTheme.labelMedium,
          theme.textTheme.labelSmall,
          theme.appBarTheme.titleTextStyle,
          theme.chipTheme.labelStyle,
          theme.inputDecorationTheme.hintStyle,
          theme.inputDecorationTheme.helperStyle,
          theme.inputDecorationTheme.errorStyle,
          theme.filledButtonTheme.style?.textStyle?.resolve({}),
          theme.textButtonTheme.style?.textStyle?.resolve({}),
          theme.segmentedButtonTheme.style?.textStyle?.resolve({}),
        ])
          style!,
      ];

      test('writes in Inter everywhere, in a weight the app carries, never under 13', () {
        final pubspec = File('pubspec.yaml').readAsStringSync();
        final carried = {
          for (final match in RegExp(r'weight: (\d+)').allMatches(pubspec)) int.parse(match[1]!),
        };
        expect(carried, {400, 600, 700, 800});
        for (final style in styles) {
          expect(style.fontFamily, 'Inter');
          expect(carried, contains(style.fontWeight!.value));
          expect(style.fontSize, greaterThanOrEqualTo(13));
        }
      });

      test('uses amber as a ground only, never for words or edges', () {
        final filled = theme.filledButtonTheme.style!;
        expect(filled.backgroundColor?.resolve({}), BrandColors.amber);
        expect(filled.foregroundColor?.resolve({}), BrandColors.onAmber);
        expect(theme.colorScheme.primary, colors.ink);
        expect(theme.colorScheme.inversePrimary, isNot(BrandColors.amber));
        for (final style in styles) {
          expect(style.color, isNot(BrandColors.amber));
        }
      });

      test('the chosen part of a segmented button looks as a chosen chip', () {
        final parts = theme.segmentedButtonTheme.style!;
        const chosen = {WidgetState.selected};
        expect(parts.backgroundColor?.resolve(chosen), colors.ink);
        expect(parts.foregroundColor?.resolve(chosen), colors.card);
        expect(parts.backgroundColor?.resolve({}), colors.card);
        expect(parts.foregroundColor?.resolve({}), colors.ink);
        expect(parts.side?.resolve(chosen)?.color, colors.edge);
      });

      test('a chosen chip is ink with light words, another is outlined', () {
        final chips = theme.chipTheme;
        const chosen = {WidgetState.selected};
        final words = chips.labelStyle!.color! as WidgetStateColor;
        final side = chips.side! as WidgetStateBorderSide;
        expect(chips.color?.resolve(chosen), colors.ink);
        expect(words.resolve(chosen), colors.card);
        expect(side.resolve(chosen)?.color, colors.ink);
        expect(chips.color?.resolve({}), colors.card);
        expect(words.resolve({}), colors.ink);
        expect(side.resolve({})?.color, colors.edge);
      });
    });
  }
}
