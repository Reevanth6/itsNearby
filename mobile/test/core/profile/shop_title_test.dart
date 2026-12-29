import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/public_branch_reader.dart';
import 'package:itsnearby/core/profile/shop_title.dart';

import '../../support/branch_profile.dart';

// Whose page it is (DEC-084, BUG-053). The cases are the web's and the API's (`BranchNamesTests`).

ShopTitle _title(
  String business,
  String name, {
  String? businessKn,
  String? nameKn,
  String locale = 'en',
}) => shopTitleOf(
  publicBranchOf(
    branchAnswer(
      changes: {
        'businessName': business,
        'name': name,
        'businessNameKn': businessKn,
        'nameKn': nameKn,
      },
    ),
  ),
  locale,
);

void main() {
  test('says the business, then the branch an owner named by its area', () {
    expect(_title('Sri Balaji Electricals', 'Jayanagar'), (
      title: 'Sri Balaji Electricals',
      branchLine: 'Jayanagar',
      full: 'Sri Balaji Electricals – Jayanagar',
    ));
  });

  for (final (business, name, title) in [
    ('Sharma Plumbing', 'Sharma Plumbing', 'Sharma Plumbing'),
    ('Sharma Plumbing', 'Sharma Plumbing Koramangala', 'Sharma Plumbing Koramangala'),
    ('Sri Lakshmi Electricals and Sons', 'Lakshmi Electricals', 'Sri Lakshmi Electricals and Sons'),
    ('Sharma Plumbing', 'SHARMA  plumbing – HSR', 'SHARMA  plumbing – HSR'),
    ('ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್', 'ಶರ್‌ಮಾ ಪ್ಲಂಬಿಂಗ್', 'ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್'),
    ('Sharma Plumbing', '–', 'Sharma Plumbing'),
    ('!!', 'Koramangala', 'Koramangala'),
  ]) {
    test('$business and $name: one name says both', () {
      expect(_title(business, name), (title: title, branchLine: null, full: title));
    });
  }

  for (final (business, name) in [
    ('Ram Stores', 'Ramesh Stores'),
    ('Ram', 'Ramesh Stores'),
    ('Plumbing Sharma', 'Sharma Plumbing HSR'),
  ]) {
    test('$business and $name are two names', () {
      expect(_title(business, name).full, '$business – $name');
    });
  }

  const en = 'Sharma Plumbing';
  const kn = 'ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್';
  for (final (businessKn, name, nameKn, full) in [
    (kn, 'Koramangala', 'ಕೋರಮಂಗಲ', '$kn – ಕೋರಮಂಗಲ'),
    (kn, '$en Home Visits', 'ಮನೆ ಭೇಟಿ ಸೇವೆ', '$kn – ಮನೆ ಭೇಟಿ ಸೇವೆ'),
    (kn, '$en Home Visits', null, '$en Home Visits'),
    (null, '$en Koramangala', '$kn ಕೋರಮಂಗಲ', '$kn ಕೋರಮಂಗಲ'),
    (null, 'Koramangala', 'ಕೋರಮಂಗಲ', '$en – ಕೋರಮಂಗಲ'),
    (null, en, kn, kn),
    (kn, en, null, kn),
  ]) {
    test('in Kannada, judged in one script: $businessKn, $name, $nameKn', () {
      expect(_title(en, name, businessKn: businessKn, nameKn: nameKn, locale: 'kn').full, full);
    });
  }
}
