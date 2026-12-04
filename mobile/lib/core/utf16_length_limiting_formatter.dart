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
    if (!selection.isValid) return null;
    final before = selection.textBefore(oldValue.text);
    final after = selection.textAfter(oldValue.text);
    final room = maxLength - before.length - after.length;
    final text = newValue.text;
    if (room < 0 || !text.startsWith(before) || !text.endsWith(after)) return null;

    final inserted = text.substring(before.length, text.length - after.length);
    final kept = _wholeCharactersWithin(inserted, room);
    final start = before.length;
    final insertedEnd = start + inserted.length;
    final removed = inserted.length - kept.length;
    // Moves an offset in the new text to the cut text: inside the insertion it is clamped to what
    // was kept, after it it moves back by what was cut.
    int moved(int offset) {
      if (offset <= start) return offset;
      if (offset <= insertedEnd) return start + math.min(offset - start, kept.length);
      return offset - removed;
    }

    return _withOffsets(newValue, '$before$kept$after', moved);
  }

  /// Any other edit: the whole characters from the start that fit, as in Flutter's own formatter.
  TextEditingValue _cutEnd(TextEditingValue value) {
    final text = _wholeCharactersWithin(value.text, maxLength);
    return _withOffsets(value, text, (offset) => math.min(offset, text.length));
  }

  /// The cut [text], with the cursor and the keyboard's composing range moved by [moved]. A
  /// composing range cut away entirely is dropped.
  static TextEditingValue _withOffsets(
    TextEditingValue value,
    String text,
    int Function(int offset) moved,
  ) {
    final composing = TextRange(
      start: moved(value.composing.start),
      end: moved(value.composing.end),
    );
    return TextEditingValue(
      text: text,
      selection: value.selection.copyWith(
        baseOffset: moved(value.selection.baseOffset),
        extentOffset: moved(value.selection.extentOffset),
      ),
      composing: composing.isCollapsed ? TextRange.empty : composing,
    );
  }

  static String _wholeCharactersWithin(String text, int maxLength) {
    final kept = StringBuffer();
    for (final character in text.characters) {
      if (kept.length + character.length > maxLength) break;
      kept.write(character);
    }
    return kept.toString();
  }
}
