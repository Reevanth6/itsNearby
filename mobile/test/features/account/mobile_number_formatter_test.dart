import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/account/mobile_number_formatter.dart';

void main() {
  const formatter = MobileNumberFormatter();

  TextEditingValue typed(String text, {int? cursor}) => TextEditingValue(
    text: text,
    selection: TextSelection.collapsed(offset: cursor ?? text.length),
  );

  String format(String text) =>
      formatter.formatEditUpdate(TextEditingValue.empty, typed(text)).text;

  test('digits typed are kept as they are, cursor included', () {
    final value = typed('99999', cursor: 2);

    expect(formatter.formatEditUpdate(TextEditingValue.empty, value), same(value));
  });

  for (final (pasted, kept) in [
    ('+91 99999 00001', '9999900001'),
    ('91-99999-00001', '9999900001'),
    ('099999 00001', '9999900001'),
    ('99999 00001', '9999900001'),
  ]) {
    test('"$pasted" keeps the 10-digit number $kept', () {
      expect(format(pasted), kept);
    });
  }

  test('an 11th digit typed at the end is ignored', () {
    expect(format('99999000012'), '9999900001');
  });

  test('a long run of digits keeps its first 10', () {
    expect(format('9199990000123'), '9199990000');
  });

  test('a changed value puts the cursor at the end', () {
    final value = formatter.formatEditUpdate(TextEditingValue.empty, typed('+91 99999 00001'));

    expect(value.selection, const TextSelection.collapsed(offset: 10));
  });
}
