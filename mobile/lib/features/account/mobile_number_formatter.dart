import 'package:flutter/services.dart';

/// Keeps a mobile number field to its 10 digits (SCR-MC-18, +91 fixed). Anything but digits is
/// dropped, and a pasted number keeps its last 10 digits when it starts with the country code
/// ("+91 99999 00001") or a trunk 0 ("099999 00001"). Otherwise the first 10 digits are kept, so a
/// stray 11th digit typed at the end is ignored.
class MobileNumberFormatter extends TextInputFormatter {
  const MobileNumberFormatter();

  static const _digits = 10;
  static final _nonDigits = RegExp(r'\D');

  @override
  TextEditingValue formatEditUpdate(TextEditingValue oldValue, TextEditingValue newValue) {
    final digits = newValue.text.replaceAll(_nonDigits, '');
    final mobile = _mobileOf(digits);
    if (mobile == newValue.text) return newValue;
    return TextEditingValue(
      text: mobile,
      selection: TextSelection.collapsed(offset: mobile.length),
    );
  }

  static String _mobileOf(String digits) {
    if (digits.length <= _digits) return digits;
    final hasPrefix =
        (digits.length == _digits + 2 && digits.startsWith('91')) ||
        (digits.length == _digits + 1 && digits.startsWith('0'));
    return hasPrefix ? digits.substring(digits.length - _digits) : digits.substring(0, _digits);
  }
}
