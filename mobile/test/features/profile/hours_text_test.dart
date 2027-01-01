import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:itsnearby/core/profile/public_branch.dart';
import 'package:itsnearby/core/search/card_hours.dart';
import 'package:itsnearby/features/customer/profile/hours_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

/// UX review ST-043 §10: hours in 12-hour time with day names in the app's language, in
/// Asia/Kolkata; open now from the API's own answer (design §3, 01 §4.6).
void main() {
  final english = lookupAppLocalizations(const Locale('en'));
  final kannada = lookupAppLocalizations(const Locale('kn'));
  // 2026-12-15 10:00 UTC is a Tuesday, 15:30 in Bengaluru.
  final now = DateTime.utc(2026, 12, 15, 10);

  setUpAll(initializeDateFormatting);

  /// intl puts a narrow no-break space before AM and PM; the tests read it as a space.
  String plain(String text) => text.replaceAll(' ', ' ');

  WeeklyHours row(int day, String opensAt, String closesAt, {String kind = openingSchedule}) =>
      WeeklyHours(scheduleKind: kind, dayOfWeek: day, opensAt: opensAt, closesAt: closesAt);

  ProfileHours hours({bool? openNow = true, DateTime? at, bool isOpenAfter = false}) =>
      ProfileHours(
        regular: const [],
        special: const [],
        openNow: openNow,
        nextChange: at == null ? null : HoursChange(at: at, isOpenAfter: isOpenAfter),
      );

  group("a search card's state, from the API's open now (ST-097)", () {
    const split = [(opensAt: '09:00', closesAt: '13:30'), (opensAt: '16:00', closesAt: '21:00')];
    for (final (name, isOpen, today, clockUtc, text) in [
      ('open: when it closes', true, split, (4, 0), 'Open now · Closes 1:30 PM'),
      ('open again in the evening', true, split, (10, 30), 'Open now · Closes 9:00 PM'),
      ('open from its first minute', true, split, (3, 30), 'Open now · Closes 1:30 PM'),
      ('open, the list a little old: no time', true, split, (8, 0), 'Open now'),
      ('closed between: when it opens', false, split, (8, 0), 'Closed now · Opens 4:00 PM'),
      ('closed for the day', false, split, (15, 30), 'Closed now'),
      (
        'open until midnight may go on after it: no time',
        true,
        const [(opensAt: '09:00', closesAt: '24:00')],
        (10, 0),
        'Open now',
      ),
      ('no hours today', false, const <OpenInterval>[], (10, 0), 'Closed now'),
    ]) {
      test(name, () {
        final (hour, minute) = clockUtc;
        final hours = CardHours(isOpen: isOpen, today: today);

        expect(plain(cardOpenText(english, hours, DateTime.utc(2026, 12, 15, hour, minute))), text);
      });
    }
  });

  test('day names and 12-hour times in English and Kannada', () {
    expect(dayName('en', 1), 'Monday');
    expect(dayName('en', 7), 'Sunday');
    expect(dayName('kn', 1), 'ಸೋಮವಾರ');
    expect(plain(clockText('en', '09:00')), '9:00 AM');
    expect(plain(clockText('en', '18:30')), '6:30 PM');
    expect(plain(clockText('en', '24:00')), '12:00 AM');
    // Western numerals in Kannada too (OD-13).
    expect(clockText('kn', '18:30'), contains('6:30'));
  });

  test("dates as day and month, a range's two ends", () {
    expect(dateText('en', '2026-12-25'), '25 Dec');
    const oneDay = SpecialHours(dateFrom: '2026-12-25', dateTo: '2026-12-25', kind: 'CLOSED');
    const twoDays = SpecialHours(dateFrom: '2026-12-31', dateTo: '2027-01-01', kind: 'CLOSED');
    expect(specialDatesText('en', oneDay), '25 Dec');
    expect(specialDatesText('en', twoDays), '31 Dec – 1 Jan');
  });

  test("a special day's hours, emergencies only, or closed", () {
    const open = SpecialHours(
      dateFrom: '2026-12-25',
      dateTo: '2026-12-25',
      kind: specialHoursKind,
      opensAt: '10:00',
      closesAt: '14:00',
    );
    const withoutTimes = SpecialHours(
      dateFrom: '2026-12-25',
      dateTo: '2026-12-25',
      kind: specialHoursKind,
      opensAt: '10:00',
    );
    const emergency = SpecialHours(
      dateFrom: '2026-12-25',
      dateTo: '2026-12-25',
      kind: emergencyOnlyKind,
    );
    const closed = SpecialHours(dateFrom: '2026-12-25', dateTo: '2026-12-25', kind: 'CLOSED');

    expect(plain(specialText(english, 'en', open)), '10:00 AM – 2:00 PM');
    expect(specialText(english, 'en', withoutTimes), 'Closed');
    expect(specialText(english, 'en', emergency), 'Emergencies only');
    expect(specialText(english, 'en', closed), 'Closed');
  });

  test('OPENING rows decide, or SERVICE rows when there are none; EMERGENCY never', () {
    final opening = row(1, '09:00', '18:00');
    final service = row(2, '10:00', '16:00', kind: serviceSchedule);
    final emergency = row(3, '00:00', '24:00', kind: 'EMERGENCY');

    expect(decidingRows([opening, service, emergency]), [opening]);
    expect(decidingRows([service, emergency]), [service]);
    expect(decidingRows([emergency]), isEmpty);
  });

  test('the week from Monday, intervals in order, a whole day as Open 24 hours', () {
    final week = weekOf('en', [
      row(1, '14:00', '18:00'),
      row(1, '09:00', '12:00'),
      row(6, '00:00', '24:00'),
    ], 'Open 24 hours');

    expect(
      [for (final day in week) day.name],
      ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'],
    );
    expect(week[0].intervals.map(plain), ['9:00 AM – 12:00 PM', '2:00 PM – 6:00 PM']);
    expect(week[1].intervals, isEmpty);
    expect(week[5].intervals, ['Open 24 hours']);
  });

  test('days in a row with the same hours are one line; days without hours are left out', () {
    List<String> lines(List<WeeklyHours> rows) => [
      for (final run in dayRunsOf(weekOf('en', rows, 'Open 24 hours')))
        plain('${run.first}, ${run.last}, ${run.days}: ${run.intervals}'),
    ];

    expect(lines([for (var day = 1; day <= 7; day++) row(day, '00:00', '24:00')]), [
      'Monday, Sunday, 7: Open 24 hours',
    ]);
    expect(
      lines([
        row(1, '18:00', '20:00'),
        row(2, '18:00', '20:00'),
        row(2, '06:00', '09:00'),
        row(4, '18:00', '20:00'),
        row(6, '18:00', '20:00'),
        row(7, '18:00', '20:00'),
      ]),
      [
        'Monday, Monday, 1: 6:00 PM – 8:00 PM',
        'Tuesday, Tuesday, 1: 6:00 AM – 9:00 AM, 6:00 PM – 8:00 PM',
        'Thursday, Thursday, 1: 6:00 PM – 8:00 PM',
        'Saturday, Sunday, 2: 6:00 PM – 8:00 PM',
      ],
    );
    expect(lines([]), isEmpty);
  });

  group('open now from the API (design §3)', () {
    test('hours not provided', () {
      expect(plain(openNowText(english, 'en', hours(openNow: null), now)), 'Hours not provided');
    });

    test('open with no change ahead', () {
      expect(plain(openNowText(english, 'en', hours(), now)), 'Open now');
    });

    test('open, closing at a time in Bengaluru', () {
      final at = DateTime.utc(2026, 12, 15, 12, 30);

      expect(plain(openNowText(english, 'en', hours(at: at), now)), 'Open now · Closes 6:00 PM');
    });

    test('closed, opening later today', () {
      final at = DateTime.utc(2026, 12, 15, 13, 30);

      expect(
        plain(openNowText(english, 'en', hours(openNow: false, at: at, isOpenAfter: true), now)),
        'Closed now · Opens 7:00 PM',
      );
    });

    test('closed, opening on another day, named in the language', () {
      final at = DateTime.utc(2026, 12, 16, 3, 30);
      final closed = hours(openNow: false, at: at, isOpenAfter: true);

      expect(
        plain(openNowText(english, 'en', closed, now)),
        'Closed now · Opens Wednesday 9:00 AM',
      );
      expect(plain(openNowText(kannada, 'kn', closed, now)), contains('ಬುಧವಾರ'));
    });

    test("the day is Bengaluru's, not UTC's", () {
      // 20:00 UTC is 01:30 the next day in Bengaluru, as is the opening at 03:30 UTC.
      final lateNow = DateTime.utc(2026, 12, 15, 20);
      final at = DateTime.utc(2026, 12, 16, 3, 30);

      expect(
        plain(
          openNowText(english, 'en', hours(openNow: false, at: at, isOpenAfter: true), lateNow),
        ),
        'Closed now · Opens 9:00 AM',
      );
    });
  });
}
