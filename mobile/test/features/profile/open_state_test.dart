import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/core/profile/public_branch_reader.dart';
import 'package:itsnearby/features/customer/profile/open_state.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';

// Open now and the live status, with their colours, as the web's OpenNowLine: green only for open
// and neither busy nor away (PROV-06, UX-DS-01).

final _en = lookupAppLocalizations(const Locale('en'));
final _now = DateTime.utc(2026, 12, 15, 10);

OpenState _state({
  bool? openNow = true,
  String? live,
  Object? setAt = '2026-12-15T09:30:00Z',
  String expiresAt = '2026-12-15T11:00:00Z',
  bool isCurrent = true,
  String management = 'MANAGED',
}) => openStateOf(
  _en,
  publicBranchOf(
    branchAnswer(
      changes: {
        'hours': weekdayHours(openNow: openNow, nextChangeAt: null),
        'managementStatus': management,
        if (live != null)
          'liveStatus': {
            'status': live,
            'isCurrent': isCurrent,
            'setAt': setAt,
            'expiresAt': expiresAt,
          },
      },
    ),
  ),
  _now,
);

void main() {
  setUpAll(initializeDateFormatting);

  test('the colour of open now', () {
    expect(_state().openTone, LabelTone.good);
    expect(_state(live: 'AVAILABLE').openTone, LabelTone.good);
    expect(_state(live: 'BUSY').openTone, LabelTone.careful);
    expect(_state(live: 'UNAVAILABLE').openTone, LabelTone.careful);
    expect(_state(openNow: false, live: 'BUSY').openTone, LabelTone.bad);
    expect(_state(openNow: null).openTone, LabelTone.plain);
    // One that has ended says nothing of now.
    expect(_state(live: 'BUSY', isCurrent: false).openTone, LabelTone.good);
  });

  test('the live status in words, with when it was set', () {
    expect((_state().live, _state().liveTone), (null, LabelTone.plain));
    final available = _state(live: 'AVAILABLE');
    expect(
      (available.live, available.liveTone),
      ('Available now · Updated just now', LabelTone.good),
    );
    final away = _state(live: 'UNAVAILABLE', setAt: '2026-12-15T07:00:00Z');
    expect(
      (away.live, away.liveTone),
      ('Not available right now · Updated 3 hours ago', LabelTone.careful),
    );
    expect(
      _state(live: 'BUSY', setAt: '2026-12-13T07:00:00Z').live,
      'Busy right now · Updated 2 days ago',
    );
    for (final setAt in [null, 'this morning', 7]) {
      expect(_state(live: 'BUSY', setAt: setAt).live, 'Busy right now');
    }
  });

  test('one that has ended is never said as the status it was (PROV-06.1); an unmanaged shop '
      'has none (V2-LIF-03.1)', () {
    for (final ended in [
      _state(live: 'AVAILABLE', isCurrent: false),
      _state(live: 'AVAILABLE', expiresAt: '2026-12-15T10:00:00Z'),
    ]) {
      expect((ended.live, ended.liveTone), ('Not recently confirmed', LabelTone.plain));
    }
    expect(_state(live: 'AVAILABLE', management: 'UNMANAGED').live, isNull);
  });
}
