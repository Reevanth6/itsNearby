import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_page.dart';

import '../../features/results/results_test_app.dart';

// Whether a result is open (03 §4.7, ST-097): read as the web's card-hours.ts reads it.

CardHours? _hoursOf(Map<String, Object?> changes, {String kind = 'PROVIDER'}) =>
    cardsIn([resultCard(1, kind: kind, changes: changes)])!.single.hours;

void main() {
  test('open now with its hours today, in order', () {
    final hours = _hoursOf({
      'openNow': true,
      'todayHours': [
        {'opensAt': '09:00', 'closesAt': '13:30'},
        {'opensAt': '16:00', 'closesAt': '24:00'},
      ],
    })!;

    expect(hours.isOpen, isTrue);
    expect(hours.today, [
      (opensAt: '09:00', closesAt: '13:30'),
      (opensAt: '16:00', closesAt: '24:00'),
    ]);
  });

  test('closed, with no hours sent', () {
    final hours = _hoursOf({'openNow': false}, kind: 'EXACT_OFFER')!;

    expect(hours.isOpen, isFalse);
    expect(hours.today, isEmpty);
  });

  test('nothing without a state, and never for a potential seller (SRCH-05.1)', () {
    expect(_hoursOf({}), isNull);
    expect(_hoursOf({'openNow': null}), isNull);
    expect(_hoursOf({'openNow': 'yes'}), isNull);
    expect(_hoursOf({'openNow': true}, kind: 'POTENTIAL_SELLER'), isNull);
  });

  test('intervals of another shape are left out, and the card stays', () {
    final hours = _hoursOf({
      'openNow': true,
      'todayHours': [
        null,
        'all day',
        {'opensAt': '09:00'},
        {'opensAt': 9, 'closesAt': '21:00'},
        {'opensAt': '9:00', 'closesAt': '21:00'},
        {'opensAt': '09:00', 'closesAt': '24:30'},
        {'opensAt': '09:00', 'closesAt': '21:60'},
        {'opensAt': '10:00', 'closesAt': '20:00'},
      ],
    })!;

    expect(hours.today, [(opensAt: '10:00', closesAt: '20:00')]);
    expect(_hoursOf({'openNow': true, 'todayHours': 'all day'})!.today, isEmpty);
  });
}
