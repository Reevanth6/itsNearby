import 'package:material_ui/material_ui.dart';

import 'brand_colors.dart';

const _fontFamily = 'Inter';

const _controlRadius = BorderRadius.all(Radius.circular(12));
const _controlShape = RoundedRectangleBorder(borderRadius: _controlRadius);

/// Every control is at least 48 dp high (NFR-11.1).
const _controlSize = Size(48, 48);

/// The app's look, light or dark (ST-097 design §1 and §2, DEC-081): ink for what is chosen, linked
/// or typed, amber only as the main button's ground, white cards on a grey page.
ThemeData brandTheme(Brightness brightness) {
  final colors = BrandColors.forBrightness(brightness);
  final text = _textTheme(colors);
  return ThemeData(
    colorScheme: _colorScheme(brightness, colors),
    fontFamily: _fontFamily,
    textTheme: text,
    scaffoldBackgroundColor: colors.canvas,
    appBarTheme: AppBarTheme(
      backgroundColor: colors.card,
      foregroundColor: colors.ink,
      elevation: 0,
      scrolledUnderElevation: 0,
      centerTitle: false,
      // Each page with words in its bar has a Back before them, with room of its own.
      titleSpacing: 0,
      titleTextStyle: text.titleLarge,
      shape: Border(bottom: BorderSide(color: colors.hairline)),
    ),
    cardTheme: CardThemeData(
      color: colors.card,
      elevation: 0,
      shape: RoundedRectangleBorder(
        borderRadius: const BorderRadius.all(Radius.circular(16)),
        side: BorderSide(color: colors.hairline),
      ),
    ),
    chipTheme: _chipTheme(colors, text),
    segmentedButtonTheme: _segmentsTheme(colors, text),
    inputDecorationTheme: _inputTheme(colors, text),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        backgroundColor: BrandColors.amber,
        foregroundColor: BrandColors.onAmber,
        minimumSize: _controlSize,
        shape: _controlShape,
        textStyle: text.labelLarge?.copyWith(fontWeight: FontWeight.w700),
      ),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        backgroundColor: colors.card,
        foregroundColor: colors.ink,
        minimumSize: _controlSize,
        shape: _controlShape,
        side: BorderSide(color: colors.edge),
      ),
    ),
    // Underlined, as a link: ink alone wouldn't tell it from the words around it (WCAG 1.4.1).
    textButtonTheme: TextButtonThemeData(
      style: TextButton.styleFrom(
        foregroundColor: colors.ink,
        minimumSize: _controlSize,
        textStyle: text.labelLarge?.copyWith(decoration: TextDecoration.underline),
      ),
    ),
    dialogTheme: const DialogThemeData(
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.all(Radius.circular(16))),
    ),
  );
}

ColorScheme _colorScheme(Brightness brightness, BrandColors colors) => ColorScheme(
  brightness: brightness,
  primary: colors.ink,
  onPrimary: colors.card,
  primaryContainer: colors.tile,
  onPrimaryContainer: colors.ink,
  secondary: colors.ink,
  onSecondary: colors.card,
  secondaryContainer: colors.tile,
  onSecondaryContainer: colors.ink,
  error: colors.bad,
  onError: colors.card,
  errorContainer: colors.badGround,
  onErrorContainer: colors.bad,
  surface: colors.card,
  onSurface: colors.ink,
  onSurfaceVariant: colors.mutedInk,
  surfaceContainerLowest: colors.card,
  surfaceContainerLow: colors.card,
  surfaceContainer: colors.card,
  surfaceContainerHigh: colors.card,
  surfaceContainerHighest: colors.sunken,
  outline: colors.edge,
  outlineVariant: colors.hairline,
  inverseSurface: colors.ink,
  onInverseSurface: colors.card,
  inversePrimary: colors.card,
  surfaceTint: Colors.transparent,
);

/// The sizes the app uses. Body text is 16, and nothing a person must read is under 13. Only the
/// weights that the font files hold: 400, 600, 700 and 800. Each names its font: a style given to a
/// control's own theme doesn't get [ThemeData]'s.
TextTheme _textTheme(BrandColors colors) {
  TextStyle style(double size, FontWeight weight, {double height = 1.45, Color? color}) =>
      TextStyle(
        fontFamily: _fontFamily,
        fontSize: size,
        fontWeight: weight,
        height: height,
        letterSpacing: size > 20 ? size * -0.02 : 0,
        color: color ?? colors.ink,
      );
  return TextTheme(
    headlineSmall: style(26, FontWeight.w800, height: 1.2),
    titleLarge: style(20, FontWeight.w700, height: 1.28),
    titleMedium: style(18, FontWeight.w700, height: 1.28),
    titleSmall: style(16, FontWeight.w700, height: 1.28),
    bodyLarge: style(16, FontWeight.w400),
    bodyMedium: style(16, FontWeight.w400),
    bodySmall: style(14, FontWeight.w400, color: colors.mutedInk),
    labelLarge: style(16, FontWeight.w600, height: 1.28),
    labelMedium: style(14, FontWeight.w600, height: 1.28),
    labelSmall: style(13, FontWeight.w600, height: 1.28),
  );
}

Color _on(Set<WidgetState> states, {required Color chosen, required Color other}) =>
    states.contains(WidgetState.selected) ? chosen : other;

/// A chosen chip is ink with light words, the others are outlined; the tick isn't needed beside it.
ChipThemeData _chipTheme(BrandColors colors, TextTheme text) {
  return ChipThemeData(
    showCheckmark: false,
    shape: const StadiumBorder(),
    side: WidgetStateBorderSide.resolveWith(
      (states) => BorderSide(
        color: _on(states, chosen: colors.ink, other: colors.edge),
      ),
    ),
    color: WidgetStateProperty.resolveWith(
      (states) => _on(states, chosen: colors.ink, other: colors.card),
    ),
    labelStyle: text.labelMedium?.copyWith(
      color: WidgetStateColor.resolveWith(
        (states) => _on(states, chosen: colors.card, other: colors.ink),
      ),
    ),
    iconTheme: IconThemeData(color: colors.ink, size: 18),
    deleteIconColor: colors.ink,
  );
}

/// The chosen part of a segmented button, as a chosen chip.
SegmentedButtonThemeData _segmentsTheme(BrandColors colors, TextTheme text) =>
    SegmentedButtonThemeData(
      style: ButtonStyle(
        backgroundColor: WidgetStateProperty.resolveWith(
          (states) => _on(states, chosen: colors.ink, other: colors.card),
        ),
        foregroundColor: WidgetStateProperty.resolveWith(
          (states) => _on(states, chosen: colors.card, other: colors.ink),
        ),
        textStyle: WidgetStatePropertyAll(text.labelMedium),
        side: WidgetStatePropertyAll(BorderSide(color: colors.edge)),
      ),
    );

InputDecorationThemeData _inputTheme(BrandColors colors, TextTheme text) {
  OutlineInputBorder edge(Color color, [double width = 1]) => OutlineInputBorder(
    borderRadius: _controlRadius,
    borderSide: BorderSide(color: color, width: width),
  );
  return InputDecorationThemeData(
    filled: true,
    fillColor: colors.card,
    border: edge(colors.edge),
    enabledBorder: edge(colors.edge),
    focusedBorder: edge(colors.ink, 2),
    errorBorder: edge(colors.bad),
    focusedErrorBorder: edge(colors.bad, 2),
    hintStyle: text.bodyLarge?.copyWith(color: colors.mutedInk),
    helperStyle: text.bodySmall,
    // Flutter cuts a hint at one line unless told (BUG-060). The longest, at twice the text size on
    // a small phone, takes about six.
    helperMaxLines: 10,
    errorStyle: text.bodySmall?.copyWith(color: colors.bad),
  );
}
