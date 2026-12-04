import 'dart:math' as math;

import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart' show StringCharacters;

/// Keeps text within [maxLength] UTF-16 code units, the unit the API counts (DEC-010), without
/// splitting a character. Flutter's `LengthLimitingTextInputFormatter` counts characters
/// (grapheme clusters) instead, and a Kannada letter is often 2–4 code units, so its limit lets
/// through text the API refuses (D013).
class Utf16LengthLimitingTextInputFormatter extends TextInputFormatter {
  const Utf16LengthLimitingTextInputFormatter(this.maxLength);

  final int maxLength;

  @override
  TextEditingValue formatEditUpdate(TextEditingValue oldValue, TextEditingValue newValue) {
    if (newValue.text.length <= maxLength) return newValue;
    // Typing into a full box changes nothing, so the cursor stays put. A selection in a full box
    // is replaced like in any other box, and what replaces it is cut below.
    if (oldValue.text.length == maxLength && oldValue.selection.isCollapsed) return oldValue;
    return _cut(newValue);
  }

  /// The whole characters that fit. The cursor and the keyboard's composing range stay where they
  /// were, clamped to the shorter text, as in Flutter's own formatter.
  TextEditingValue _cut(TextEditingValue value) {
    final kept = StringBuffer();
    for (final character in value.text.characters) {
      if (kept.length + character.length > maxLength) break;
      kept.write(character);
    }
    final text = kept.toString();
    final composing = value.composing;
    return TextEditingValue(
      text: text,
      selection: value.selection.copyWith(
        baseOffset: math.min(value.selection.start, text.length),
        extentOffset: math.min(value.selection.end, text.length),
      ),
      composing: !composing.isCollapsed && composing.start < text.length
          ? TextRange(start: composing.start, end: math.min(composing.end, text.length))
          : TextRange.empty,
    );
  }
}
