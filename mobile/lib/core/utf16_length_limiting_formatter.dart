import 'dart:math' as math;

import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart' show StringCharacters;

/// Keeps text within [maxLength] UTF-16 code units, the unit the API counts (DEC-010), without
/// splitting a character. Flutter's `LengthLimitingTextInputFormatter` counts characters
/// (grapheme clusters) instead, and a Kannada letter is often 2–4 code units, so its limit lets
/// through text the API refuses (D013).
///
/// Android only for now: it cuts while a keyboard is still composing, which Flutter avoids on iOS
/// (`MaxLengthEnforcement.truncateAfterCompositionEnds`). Check Kannada keyboards on iOS before
/// using it there.
class Utf16LengthLimitingTextInputFormatter extends TextInputFormatter {
  const Utf16LengthLimitingTextInputFormatter(this.maxLength);

  final int maxLength;

  @override
  TextEditingValue formatEditUpdate(TextEditingValue oldValue, TextEditingValue newValue) {
    if (newValue.text.length <= maxLength) return newValue;
    return _cutInsertion(oldValue, newValue) ?? _cutEnd(newValue);
  }

  /// When the edit replaced the old selection (typing, pasting), the text around it stays and only
  /// what was inserted is cut, as the browser's `maxlength` does: a letter typed into a full box is
  /// dropped instead of deleting the end of the query. Null when the edit was anything else.
  TextEditingValue? _cutInsertion(TextEditingValue oldValue, TextEditingValue newValue) {
    final selection = oldValue.selection;
    // A controller's value set in code can carry a selection beyond its text.
    if (!selection.isValid || selection.end > oldValue.text.length) return null;
    final before = selection.textBefore(oldValue.text);
    final after = selection.textAfter(oldValue.text);
    final roomInCodeUnits = maxLength - before.length - after.length;
    final text = newValue.text;
    if (roomInCodeUnits < 0 || !text.startsWith(before) || !text.endsWith(after)) return null;

    final inserted = text.substring(before.length, text.length - after.length);
    final kept = _takeWholeCharacters(inserted, roomInCodeUnits);
    final insertedStart = before.length;
    final insertedEnd = insertedStart + inserted.length;
    final removedCodeUnits = inserted.length - kept.length;
    // Moves an offset in the new text to the cut text: inside the insertion it is clamped to what
    // was kept, after it it moves back by what was cut.
    int moveOffset(int offset) {
      if (offset <= insertedStart) return offset;
      if (offset <= insertedEnd) return math.min(offset, insertedStart + kept.length);
      return offset - removedCodeUnits;
    }

    return _applyCut(newValue, '$before$kept$after', moveOffset);
  }

  /// Any other edit: the whole characters from the start that fit, as in Flutter's own formatter.
  TextEditingValue _cutEnd(TextEditingValue value) {
    final text = _takeWholeCharacters(value.text, maxLength);
    return _applyCut(value, text, (offset) => math.min(offset, text.length));
  }

  /// The cut [text], with the cursor and the keyboard's composing range moved by [moveOffset]. A
  /// composing range cut away entirely is dropped.
  static TextEditingValue _applyCut(
    TextEditingValue value,
    String text,
    int Function(int offset) moveOffset,
  ) {
    final composing = TextRange(
      start: moveOffset(value.composing.start),
      end: moveOffset(value.composing.end),
    );
    return TextEditingValue(
      text: text,
      selection: value.selection.copyWith(
        baseOffset: moveOffset(value.selection.baseOffset),
        extentOffset: moveOffset(value.selection.extentOffset),
      ),
      composing: composing.isCollapsed ? TextRange.empty : composing,
    );
  }

  /// The whole characters at the start of [text] that fit in [maxCodeUnits].
  static String _takeWholeCharacters(String text, int maxCodeUnits) {
    final kept = StringBuffer();
    for (final character in text.characters) {
      if (kept.length + character.length > maxCodeUnits) break;
      kept.write(character);
    }
    return kept.toString();
  }
}
