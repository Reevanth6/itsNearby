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
    // Typing into a full box changes nothing, so the cursor stays where it was.
    if (oldValue.text.length == maxLength) return oldValue;
    // A paste that doesn't fit keeps the whole characters that do.
    final kept = StringBuffer();
    for (final character in newValue.text.characters) {
      if (kept.length + character.length > maxLength) break;
      kept.write(character);
    }
    final text = kept.toString();
    return TextEditingValue(
      text: text,
      selection: TextSelection.collapsed(offset: text.length),
    );
  }
}
