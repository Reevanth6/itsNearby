import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/utf16_length_limiting_formatter.dart';

/// The conjunct "ಕ್ಷ": 3 UTF-16 code units, which Unicode splits into 2 characters ("ಕ್" and "ಷ").
const _ksha = 'ಕ್ಷ';

/// "ಕಿ": one character (grapheme cluster) of 2 code units, a consonant and its vowel sign.
const _ki = 'ಕಿ';

TextEditingValue _value(String text, {int? cursor, TextRange composing = TextRange.empty}) =>
    TextEditingValue(
      text: text,
      selection: TextSelection.collapsed(offset: cursor ?? text.length),
      composing: composing,
    );

void main() {
  const formatter = Utf16LengthLimitingTextInputFormatter(60);

  test('text within the limit is kept as typed', () {
    final typed = _value(_ksha * 20); // exactly 60 code units

    expect(formatter.formatEditUpdate(_value(''), typed), same(typed));
  });

  test('Kannada is limited by code units, as the API counts, not by characters (DEC-010)', () {
    // 50 characters: within a 60-character limit, but 75 code units, which the API refuses.
    final pasted = formatter.formatEditUpdate(_value(''), _value(_ksha * 25));

    expect(pasted.text, _ksha * 20);
    expect(pasted.text.length, 60);
    expect(pasted.selection, const TextSelection.collapsed(offset: 60));
  });

  test('a character that would cross the limit is left out whole, never split', () {
    final pasted = formatter.formatEditUpdate(_value(''), _value('ಅ${_ki * 30}'));

    // 59 code units: the next "ಕಿ" would make 61, and cutting at 60 would leave "ಕ" without "ಿ".
    expect(pasted.text, 'ಅ${_ki * 29}');
  });

  test('typing into a full box changes nothing and keeps the cursor (DEC-010)', () {
    final full = _value('a' * 60, cursor: 10);

    final typed = formatter.formatEditUpdate(full, _value('${'a' * 10}b${'a' * 50}', cursor: 11));

    expect(typed.text, full.text);
    expect(typed.selection, full.selection);
  });

  test('a letter that does not fit is dropped, not the end of the query, as on the web (D013)', () {
    // 59 units: "ಕಿ" (2 units) typed at the cursor doesn't fit, and the last "a" stays.
    final typed = formatter.formatEditUpdate(
      _value('a' * 59, cursor: 10),
      _value('${'a' * 10}$_ki${'a' * 49}', cursor: 12),
    );

    expect(typed.text, 'a' * 59);
    expect(typed.selection, const TextSelection.collapsed(offset: 10));
  });

  test('pasting over a selection in a full box replaces it, cut to fit (DEC-010)', () {
    final full = TextEditingValue(
      text: 'a' * 60,
      selection: const TextSelection(baseOffset: 0, extentOffset: 60),
    );

    final pasted = formatter.formatEditUpdate(full, _value(_ksha * 25));

    expect(pasted.text, _ksha * 20);
    expect(pasted.selection, const TextSelection.collapsed(offset: 60));
  });

  test(
    'a paste in the middle keeps the text around it and the cursor after what was kept (D013)',
    () {
      final before = _value('a' * 50, cursor: 10);
      final pasted = _value('${'a' * 10}${_ki * 10}${'a' * 40}', cursor: 30);

      final cut = formatter.formatEditUpdate(before, pasted);

      // Room for 10 code units: 5 of the 10 "ಕಿ".
      expect(cut.text, '${'a' * 10}${_ki * 5}${'a' * 40}');
      expect(cut.selection, const TextSelection.collapsed(offset: 20));
    },
  );

  test('a selection after the insertion moves back by what was cut (D013)', () {
    final pasted = TextEditingValue(
      text: '${'a' * 10}${'b' * 20}${'a' * 40}',
      selection: const TextSelection(baseOffset: 40, extentOffset: 45),
    );

    final cut = formatter.formatEditUpdate(_value('a' * 50, cursor: 10), pasted);

    expect(cut.text, '${'a' * 10}${'b' * 10}${'a' * 40}');
    expect(cut.selection, const TextSelection(baseOffset: 30, extentOffset: 35));
  });

  test("the keyboard's composing range is kept, clamped to the cut text (D013)", () {
    final composing = _value('a' * 70, cursor: 65, composing: const TextRange(start: 55, end: 65));

    final cut = formatter.formatEditUpdate(_value('a' * 55), composing);

    expect(cut.composing, const TextRange(start: 55, end: 60));
    expect(cut.selection, const TextSelection.collapsed(offset: 60));
  });

  test('a composing range that was cut away entirely is dropped (D013)', () {
    final composing = _value('a' * 70, cursor: 70, composing: const TextRange(start: 62, end: 70));

    expect(formatter.formatEditUpdate(_value(''), composing).composing, TextRange.empty);
  });

  group('any other edit keeps the characters from the start that fit (DEC-010)', () {
    final tooLong = _value('${'b' * 5}${'a' * 60}', composing: const TextRange(start: 0, end: 5));

    test('when the old value had no selection', () {
      const old = TextEditingValue(text: 'abc', selection: TextSelection.collapsed(offset: -1));

      final cut = formatter.formatEditUpdate(old, tooLong);

      expect(cut.text, '${'b' * 5}${'a' * 55}');
      expect(cut.selection, const TextSelection.collapsed(offset: 60));
      expect(cut.composing, const TextRange(start: 0, end: 5));
    });

    test('when the old selection runs past the old text (a value set in code)', () {
      const old = TextEditingValue(text: 'abc', selection: TextSelection.collapsed(offset: 10));

      final cut = formatter.formatEditUpdate(old, tooLong);

      expect(cut.text, '${'b' * 5}${'a' * 55}');
      expect(cut.selection, const TextSelection.collapsed(offset: 60));
      expect(cut.composing, const TextRange(start: 0, end: 5));
    });

    test('when the text before the old cursor changed (autocorrect)', () {
      final cut = formatter.formatEditUpdate(_value('c' * 10), tooLong);

      expect(cut.text, '${'b' * 5}${'a' * 55}');
    });

    test('when the text after the old cursor changed', () {
      final cut = formatter.formatEditUpdate(_value('c' * 10, cursor: 0), tooLong);

      expect(cut.text, '${'b' * 5}${'a' * 55}');
    });

    test('when the old text was already over the limit', () {
      final cut = formatter.formatEditUpdate(_value('b' * 61), _value('b' * 62));

      expect(cut.text, 'b' * 60);
    });
  });
}
