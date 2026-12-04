import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/utf16_length_limiting_formatter.dart';

/// The conjunct "ಕ್ಷ": 3 UTF-16 code units, which Unicode splits into 2 characters ("ಕ್" and "ಷ").
const _ksha = 'ಕ್ಷ';

/// "ಕಿ": one character (grapheme cluster) of 2 code units, a consonant and its vowel sign.
const _ki = 'ಕಿ';

TextEditingValue _value(String text) => TextEditingValue(
  text: text,
  selection: TextSelection.collapsed(offset: text.length),
);

void main() {
  const formatter = Utf16LengthLimitingTextInputFormatter(60);

  test('text within the limit is kept as typed', () {
    final typed = _value(_ksha * 20); // exactly 60 code units

    expect(formatter.formatEditUpdate(_value(''), typed), same(typed));
  });

  test('Kannada is limited by code units, as the API counts, not by letters (DEC-010)', () {
    // 50 characters: within a 60-character limit, but 75 code units, which the API refuses.
    final pasted = formatter.formatEditUpdate(_value(''), _value(_ksha * 25));

    expect(pasted.text, _ksha * 20);
    expect(pasted.text.length, 60);
    expect(pasted.selection, const TextSelection.collapsed(offset: 60));
  });

  test('a character that would cross the limit is left out whole, never split', () {
    final pasted = formatter.formatEditUpdate(_value(''), _value('ಅ${_ki * 30}'));

    // 59 code units: the next "ಕಿ" would make 61, and cutting at 60 would leave "ಕ" without its "ಿ".
    expect(pasted.text, 'ಅ${_ki * 29}');
  });

  test('typing into a full box changes nothing and keeps the cursor', () {
    final full = TextEditingValue(
      text: 'a' * 60,
      selection: const TextSelection.collapsed(offset: 10),
    );
    final typed = TextEditingValue(
      text: '${'a' * 10}b${'a' * 50}',
      selection: const TextSelection.collapsed(offset: 11),
    );

    expect(formatter.formatEditUpdate(full, typed), same(full));
  });
}
