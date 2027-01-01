import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/core/provider/provider_models.dart';
import 'package:itsnearby/features/provider/special/special_checks.dart';
import 'package:itsnearby/features/provider/special/special_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations_en.dart';

// The special days' rules and words (ST-054 m2b2; PO AC-m2.7), without a screen.

const _christmas = SpecialHoursEntry(dateFrom: '2026-12-24', dateTo: '2026-12-26', kind: 'CLOSED');

void main() {
  final strings = AppLocalizationsEn();
  setUpAll(() => initializeDateFormatting('en'));

  group('overlapOf: both ends are included, as the API counts them', () {
    for (final (dateFrom, dateTo, overlaps) in [
      ('2026-12-20', '2026-12-23', false),
      ('2026-12-20', '2026-12-24', true),
      ('2026-12-25', '2026-12-25', true),
      ('2026-12-26', '2026-12-30', true),
      ('2026-12-27', '2026-12-30', false),
      ('2026-12-20', '2026-12-31', true),
    ]) {
      test('$dateFrom to $dateTo', () {
        expect(overlapOf(dateFrom, dateTo, [_christmas]), overlaps ? _christmas : isNull);
      });
    }
  });

  group('problemsOfDraft', () {
    test('no dates, no times for special hours, a control character in the note', () {
      const draft = SpecialDraft(kind: kindSpecialHours, opensAt: '10:00', note: 'Back\tsoon');

      expect(problemsOfDraft(draft, const []), {
        SpecialField.dates: isA<NoDates>(),
        SpecialField.times: isA<NoTimes>(),
        SpecialField.note: isA<NoteNotOneLine>(),
      });
    });

    test('the same opening and closing time; a closure needs no times', () {
      const draft = SpecialDraft(
        dateFrom: '2026-12-31',
        dateTo: '2026-12-31',
        kind: kindEmergencyOnly,
        opensAt: '10:00',
        closesAt: '10:00',
      );

      expect(problemsOfDraft(draft, const [_christmas]), {
        SpecialField.times: isA<SameSpecialTimes>(),
      });
      expect(problemsOfDraft(draft.copyWith(kind: kindClosed), const [_christmas]), isEmpty);
    });

    test("an overlap names the other row's dates", () {
      const draft = SpecialDraft(dateFrom: '2026-12-26', dateTo: '2026-12-27');

      final problem = problemsOfDraft(draft, const [_christmas])[SpecialField.dates];

      expect(problemTextOfSpecial(strings, problem!), contains('24 Dec – 26 Dec'));
    });
  });

  test("S-74: the note's check takes the API's control characters, and only them", () {
    for (final (character, isRefused) in [
      ('\u0000', true),
      ('\u001f', true),
      ('\u0020', false),
      ('\u007e', false),
      ('\u007f', true),
      ('\u0080', true),
      ('\u009f', true),
      ('\u00a0', false),
    ]) {
      final problems = problemsOfDraft(SpecialDraft(note: 'a${character}b'), const []);
      expect(
        problems[SpecialField.note],
        isRefused ? isA<NoteNotOneLine>() : isNull,
        reason: 'U+${character.codeUnitAt(0).toRadixString(16)}',
      );
    }
  });

  test('toEntry: a closure sends no times, the note trimmed, a blank one left out', () {
    const draft = SpecialDraft(
      dateFrom: '2026-12-25',
      dateTo: '2026-12-25',
      opensAt: '10:00',
      closesAt: '14:00',
      note: '  ',
    );

    expect(
      draft.toEntry(),
      const SpecialHoursEntry(dateFrom: '2026-12-25', dateTo: '2026-12-25', kind: kindClosed),
    );
    expect(
      draft.copyWith(kind: kindSpecialHours, note: ' Christmas ').toEntry(),
      const SpecialHoursEntry(
        dateFrom: '2026-12-25',
        dateTo: '2026-12-25',
        kind: kindSpecialHours,
        opensAt: '10:00',
        closesAt: '14:00',
        note: 'Christmas',
      ),
    );
  });

  test('two entries alike are equal, with one hash; a change of any field is another', () {
    const same = SpecialHoursEntry(dateFrom: '2026-12-24', dateTo: '2026-12-26', kind: 'CLOSED');

    expect(same, _christmas);
    expect(same.hashCode, _christmas.hashCode);
    for (final other in const [
      SpecialHoursEntry(dateFrom: '2026-12-23', dateTo: '2026-12-26', kind: 'CLOSED'),
      SpecialHoursEntry(dateFrom: '2026-12-24', dateTo: '2026-12-27', kind: 'CLOSED'),
      SpecialHoursEntry(dateFrom: '2026-12-24', dateTo: '2026-12-26', kind: 'EMERGENCY_ONLY'),
      SpecialHoursEntry(dateFrom: '2026-12-24', dateTo: '2026-12-26', kind: 'CLOSED', opensAt: 'x'),
      SpecialHoursEntry(
        dateFrom: '2026-12-24',
        dateTo: '2026-12-26',
        kind: 'CLOSED',
        closesAt: 'x',
      ),
      SpecialHoursEntry(dateFrom: '2026-12-24', dateTo: '2026-12-26', kind: 'CLOSED', note: 'x'),
    ]) {
      expect(other, isNot(_christmas));
    }
  });

  group('refusals', () {
    test('each field the API names goes to its field when the form shows it', () {
      ApiProblem badField(String field) =>
          ApiProblem(400, 'validation_failed', errors: [FieldProblem(field, 'invalid')]);

      const closure = SpecialDraft();
      const withTimes = SpecialDraft(kind: kindSpecialHours);

      void expectRefusal(
        ApiProblem problem,
        SpecialField field,
        Matcher refusal, {
        SpecialDraft sent = closure,
      }) {
        final (refusedField, refused) = refusalOf(problem, sent)!;
        expect(refusedField, field, reason: '$problem');
        expect(refused, refusal, reason: '$problem');
      }

      expectRefusal(badField('dateFrom'), SpecialField.dates, isA<PastDate>());
      expectRefusal(badField('dateTo'), SpecialField.dates, isA<TooFarDate>());
      expectRefusal(badField('note'), SpecialField.note, isA<RefusedField>());
      for (final time in ['opensAt', 'closesAt']) {
        expectRefusal(badField(time), SpecialField.times, isA<RefusedField>(), sent: withTimes);
        expect(refusalOf(badField(time), closure), isNull, reason: 'no times on a closure');
      }
      expect(refusalOf(badField('kind'), withTimes), isNull, reason: 'the kind has no error');
      expectRefusal(
        const ApiProblem(422, 'contact_details_not_allowed'),
        SpecialField.note,
        isA<NoteHasContacts>(),
      );
      expect(refusalOf(const ApiProblem(400, 'validation_failed'), closure), isNull);
      expect(refusalOf(const ApiProblem(422, 'special_hours_limit_reached'), closure), isNull);
    });

    test('S-68: only an answer that may still mean "added" keeps the key', () {
      for (final (problem, isKept) in [
        (ApiProblem.network, true),
        (ApiProblem.unknown, true),
        (const ApiProblem(503, 'unavailable'), true),
        (const ApiProblem(429, 'rate_limited'), true),
        (const ApiProblem(409, 'idempotency_in_progress'), true),
        (const ApiProblem(409, 'conflict'), false),
        (const ApiProblem(400, 'validation_failed'), false),
        (const ApiProblem(422, 'special_hours_limit_reached'), false),
        (const ApiProblem(404, 'not_found'), false),
      ]) {
        expect(mayStillBeAdded(problem), isKept, reason: '$problem');
      }
      expect(isOverlap(const ApiProblem(409, 'idempotency_in_progress')), isFalse);
      expect(isOverlap(const ApiProblem(409, 'other')), isFalse);
      expect(isOverlap(const ApiProblem(409, 'conflict')), isTrue);
    });
  });

  group('dates', () {
    test("today is Bengaluru's: 18:30 UTC is already the next day there", () {
      expect(indiaDateOf(DateTime.utc(2026, 12, 20, 18, 29)), '2026-12-20');
      expect(indiaDateOf(DateTime.utc(2026, 12, 20, 18, 30)), '2026-12-21');
    });

    test('DEC-054: a row has started when it began before today; one of today has not', () {
      expect(hasStarted(_christmas, '2026-12-24'), isFalse);
      expect(hasStarted(_christmas, '2026-12-25'), isTrue);
    });

    test('a picker date is that local day, read back the same', () {
      final date = pickerDateOf('2027-01-05');

      expect((date.year, date.month, date.day, date.hour, date.isUtc), (2027, 1, 5, 0, false));
      expect(dateKeyOf(date), '2027-01-05');
    });
  });

  group('words', () {
    test('a kind this app does not know reads as changed hours, in no colour', () {
      expect(kindTextOf(strings, 'HOLIDAY_SALE'), 'Changed hours');
      expect(kindToneOf('HOLIDAY_SALE'), LabelTone.plain);
      expect(kindToneOf(kindClosed), LabelTone.bad);
      expect(kindToneOf(kindSpecialHours), LabelTone.careful);
      expect(kindToneOf(kindEmergencyOnly), LabelTone.plain);
    });

    test('a row with hours names them, "next day" past midnight', () {
      const late = SpecialHoursEntry(
        dateFrom: '2026-12-31',
        dateTo: '2026-12-31',
        kind: kindEmergencyOnly,
        opensAt: '20:00',
        closesAt: '02:00',
      );

      expect(hoursTextOf(strings, late), '8:00 PM – 2:00 AM (next day)');
      expect(hoursTextOf(strings, _christmas), isNull);
      expect(entryDatesOf(strings, late), '31 Dec');
    });

    test('a failure says why: limit, refused, no access, too many, offline, otherwise', () {
      for (final (problem, text) in [
        (const ApiProblem(422, 'special_hours_limit_reached'), strings.mpSpecialErrLimit),
        (const ApiProblem(422, 'other'), strings.mpSpecialErrRefused),
        (const ApiProblem(400, 'validation_failed'), strings.mpSpecialErrRefused),
        (const ApiProblem(403, 'forbidden'), strings.mpCommonNoAccess),
        (const ApiProblem(429, 'rate_limited'), strings.mpCommonTryLater),
        (ApiProblem.network, strings.mpCommonNetwork),
        (const ApiProblem(409, 'conflict'), strings.genericError),
      ]) {
        expect(failureTextOf(strings, problem), text, reason: '$problem');
      }
    });
  });
}
