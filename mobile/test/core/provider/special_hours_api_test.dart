import 'dart:math';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/provider_api.dart';
import 'package:itsnearby/core/provider/provider_models.dart';
import 'package:itsnearby/core/session.dart';

import '../../features/provider/provider_fixtures.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';

// API-40.11 from the phone (ST-054 m2b2): add and delete a holiday or special hours.

void main() {
  late FakeIdentityApi api;
  late ProviderContainer container;
  late ProviderApi provider;

  setUp(() async {
    api = FakeIdentityApi(DateTime.now);
    container = testContainer(api.adapter);
    addTearDown(container.dispose);
    await container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456');
    provider = ProviderApi(container.read(sessionProvider.notifier), random: Random(1));
  });

  group("API-40.11's special hours", () {
    const path = '/v1/provider/branches/branch-1/special-hours';

    test('an add posts the row with its key, and reads the row saved', () async {
      api.answers[path] = (_) => FakeResponse(
        201,
        specialJson(
          'special-1',
          '2026-12-25',
          kind: 'SPECIAL_HOURS',
          opensAt: '10:00',
          closesAt: '14:00',
          note: 'Christmas',
        ),
      );

      final saved = await provider.addSpecialHours(
        'branch-1',
        const SpecialHoursEntry(
          dateFrom: '2026-12-25',
          dateTo: '2026-12-25',
          kind: 'SPECIAL_HOURS',
          opensAt: '10:00',
          closesAt: '14:00',
          note: 'Christmas',
        ),
        idempotencyKey: 'key-3',
      );

      final request = api.requestsTo(path).single;
      expect(request.method, 'POST');
      expect(request.headers['Idempotency-Key'], 'key-3');
      expect(request.data, {
        'dateFrom': '2026-12-25',
        'dateTo': '2026-12-25',
        'kind': 'SPECIAL_HOURS',
        'opensAt': '10:00',
        'closesAt': '14:00',
        'note': 'Christmas',
      });
      expect(saved.id, 'special-1');
      expect(saved.entry.note, 'Christmas');
    });

    test('a closure without a note sends no times and no note', () async {
      api.answers[path] = (_) => FakeResponse(201, specialJson('special-1', '2026-12-25'));

      await provider.addSpecialHours(
        'branch-1',
        const SpecialHoursEntry(dateFrom: '2026-12-25', dateTo: '2026-12-26', kind: 'CLOSED'),
        idempotencyKey: 'key-3',
      );

      expect(api.requestsTo(path).single.data, {
        'dateFrom': '2026-12-25',
        'dateTo': '2026-12-26',
        'kind': 'CLOSED',
      });
    });

    test('a delete is the DELETE of the row', () async {
      api.answers['$path/special-1'] = (_) => const FakeResponse(204);

      await provider.removeSpecialHours('branch-1', 'special-1');

      expect(api.requestsTo('$path/special-1').single.method, 'DELETE');
    });

    test('the schedule read lists the rows from today on', () async {
      api.answers['/v1/provider/branches/branch-1/schedule'] = (_) => scheduleJson(
        specialHours: [
          specialJson('special-1', '2026-12-24', dateTo: '2026-12-26'),
          specialJson(
            'special-2',
            '2026-12-31',
            kind: 'EMERGENCY_ONLY',
            opensAt: '20:00',
            closesAt: '02:00',
          ),
        ],
      );

      final rows = (await provider.branchSchedule('branch-1')).specialHours;

      expect([for (final row in rows) row.id], ['special-1', 'special-2']);
      expect(
        rows.first.entry,
        const SpecialHoursEntry(dateFrom: '2026-12-24', dateTo: '2026-12-26', kind: 'CLOSED'),
      );
      expect((rows.last.entry.opensAt, rows.last.entry.closesAt), ('20:00', '02:00'));
    });
  });
}
