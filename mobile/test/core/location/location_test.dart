import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/location/saved_places.dart';
import 'package:itsnearby/core/location/stored_location.dart';

// Where searches start from (LOC-01, ST-024): the rules, and what is kept on the phone.

final _now = DateTime.utc(2026, 12, 7, 10);

final _koramangala = LocalityChoice(
  point: const GeoPoint(12.935, 77.624),
  localityId: '0193a000-0000-7000-8000-000000000001',
  chosenAt: DateTime.utc(2026, 12, 7, 9),
  label: 'Koramangala',
);

CurrentChoice _fix({int hoursAgo = 1, bool? isInServiceRegion = true}) => CurrentChoice(
  point: const GeoPoint(12.97, 77.59),
  localityId: null,
  chosenAt: _now.subtract(Duration(hours: hoursAgo)),
  isApproximate: false,
  isInServiceRegion: isInServiceRegion,
);

const _richmondTown = ApproximateArea(
  locality: Locality(id: 'loc-9', name: 'Richmond Town', centroid: GeoPoint(12.963, 77.6)),
  attribution: 'IP Geolocation by DB-IP',
);

const _home = SavedPlace(
  id: 'place-home',
  name: PlaceName.home(),
  point: GeoPoint(12.912, 77.638),
  localityId: null,
  localityName: 'HSR Layout',
);

const _gym = SavedPlace(
  id: 'place-gym',
  name: PlaceName.other('Gym'),
  point: GeoPoint(12.912, 77.638),
  localityId: null,
  localityName: null,
);

StoredLocation _stored(Choice? lastUsed, {bool isChosenThisSession = false}) => StoredLocation(
  lastUsed: lastUsed,
  isChosenThisSession: isChosenThisSession,
  savedPlaces: const [],
);

/// What [StoredLocation.decode] makes of [value] written as JSON.
StoredLocation _decode(Object? value) => StoredLocation.decode(jsonEncode(value));

void main() {
  group('points', () {
    test('are rounded to 3 decimal places before they are kept or sent (LOC-01.4)', () {
      expect(GeoPoint.rounded(12.971_649, 77.594_51), const GeoPoint(12.972, 77.595));
    });

    test('are equal by value', () {
      expect(const GeoPoint(1, 2), const GeoPoint(1, 2));
      expect(const GeoPoint(1, 2).hashCode, const GeoPoint(1, 2).hashCode);
      expect(const GeoPoint(1, 2), isNot(const GeoPoint(1, 3)));
      expect('${const GeoPoint(1, 2)}', 'GeoPoint(1.0, 2.0)');
    });
  });

  group('a locality from API-20.7', () {
    test('has its centroid and area (DEC-014)', () {
      final locality = Locality.fromJson({
        'id': 'id-1',
        'name': 'Vinayaka Layout',
        'centroid': {'lat': 13, 'lon': 77.64},
        'area': 'Halasuru',
      });

      expect(locality.name, 'Vinayaka Layout');
      expect(locality.centroid, const GeoPoint(13, 77.64));
      expect(locality.area, 'Halasuru');
    });

    test('without a centroid is refused', () {
      expect(
        () => Locality.fromJson({'id': 'id-1', 'name': 'Koramangala', 'centroid': null}),
        throwsFormatException,
      );
    });
  });

  group('origin precedence on the phone (LOC-01.9)', () {
    test('uses a place chosen since the app started, by its own name', () {
      final origin = activeOrigin(_stored(_koramangala, isChosenThisSession: true), null, _now);

      expect(origin, isA<ChosenOrigin>().having((o) => o.isLastUsed, 'isLastUsed', false));
      expect((origin as ChosenOrigin).choice, same(_koramangala));
    });

    test('uses a place remembered from an earlier start as last used (LOC-01.8)', () {
      expect(
        activeOrigin(_stored(_koramangala), null, _now),
        isA<ChosenOrigin>().having((o) => o.isLastUsed, 'isLastUsed', true),
      );
    });

    test('uses the IP area only while nothing is chosen or remembered (LOC-01.7, DEC-016)', () {
      expect(
        activeOrigin(StoredLocation.nothing, _richmondTown, _now),
        isA<ApproximateOrigin>().having((o) => o.area, 'area', same(_richmondTown)),
      );
      expect(activeOrigin(_stored(_koramangala), _richmondTown, _now), isA<ChosenOrigin>());
    });

    test('asks for the IP area only while nothing is chosen or remembered (DEC-016)', () {
      expect(needsApproximateArea(StoredLocation.nothing), isTrue);
      expect(needsApproximateArea(_stored(_koramangala)), isFalse);
    });

    test('asks for the IP area exactly when the precedence would use it (LOC-01.9)', () {
      for (final stored in [
        StoredLocation.nothing,
        _stored(null).copyWithPlaces([_home]),
        _stored(_koramangala),
        _stored(_koramangala, isChosenThisSession: true),
        _stored(_fix(hoursAgo: 30)),
        _stored(_gym.toChoice(chosenAt: _now)),
      ]) {
        final usesIt = activeOrigin(stored, _richmondTown, _now) is ApproximateOrigin;

        expect(needsApproximateArea(stored), usesIt, reason: stored.encode());
      }
    });

    test('has no origin when nothing is known: there is no default (owner, DEC-016)', () {
      expect(activeOrigin(StoredLocation.nothing, null, _now), isA<NoOrigin>());
    });

    for (final (hoursAgo, isStale) in [(23, false), (25, true)]) {
      test('calls a fix $hoursAgo hours old stale: $isStale (LOC-01.8, 24 h)', () {
        final origin = activeOrigin(_stored(_fix(hoursAgo: hoursAgo)), null, _now) as ChosenOrigin;

        expect(origin.isStale, isStale);
      });
    }

    test('never calls a chosen locality stale: it does not move', () {
      final origin = activeOrigin(_stored(_koramangala), null, _now.add(const Duration(days: 300)));

      expect((origin as ChosenOrigin).isStale, isFalse);
    });

    test('sends the chosen point, the IP area as a rounded point, none for nothing '
        '(LOC-01.7, LOC-01.9)', () {
      expect(originPoint(activeOrigin(_stored(_koramangala), null, _now)), _koramangala.point);
      // As the web (DEC-026 item 3): a point, never the area's locality id (ST-036 design §2).
      const unrounded = ApproximateArea(
        locality: Locality(
          id: 'loc-9',
          name: 'Richmond Town',
          centroid: GeoPoint(12.96349, 77.60051),
        ),
        attribution: null,
      );
      expect(originPoint(const ApproximateOrigin(unrounded)), const GeoPoint(12.963, 77.601));
      expect(originPoint(const NoOrigin()), isNull);
    });
  });

  group('what can be saved as a place (LOC-02)', () {
    ChosenOrigin chosen(Choice choice) => ChosenOrigin(choice, isLastUsed: false, isStale: false);

    test('is a chosen locality or a fix inside Bengaluru', () {
      final inside = _fix();

      expect(savableChoice(chosen(_koramangala)), same(_koramangala));
      expect(savableChoice(chosen(inside)), same(inside));
    });

    test('is never a fix outside or not known inside Bengaluru, a saved place or the IP area', () {
      final saved = _home.toChoice(chosenAt: _now);

      expect(savableChoice(chosen(_fix(isInServiceRegion: false))), isNull);
      expect(savableChoice(chosen(_fix(isInServiceRegion: null))), isNull);
      expect(savableChoice(chosen(saved)), isNull);
      expect(savableChoice(const ApproximateOrigin(_richmondTown)), isNull);
      expect(savableChoice(const NoOrigin()), isNull);
    });
  });

  group('a place saved from the chosen origin (LOC-02.1)', () {
    test('is named Home or Work by its label, or by the trimmed name typed', () {
      expect(PlaceName.of(SavedLocationLabel.home, 'ignored').toJson(), {
        'label': 'HOME',
        'customName': null,
      });
      expect(PlaceName.of(SavedLocationLabel.work, '').label, SavedLocationLabel.work);
      expect(PlaceName.of(SavedLocationLabel.other, '  Gym ').customName, 'Gym');
    });

    test("keeps a locality's name as its area, and none for a fix", () {
      final fromLocality = SavedPlace.from(_koramangala, id: 'p1', name: const PlaceName.home());
      expect(fromLocality.point, _koramangala.point);
      expect(fromLocality.localityId, _koramangala.localityId);
      expect(fromLocality.localityName, 'Koramangala');

      final fromFix = SavedPlace.from(_fix(), id: 'p2', name: const PlaceName.work());
      expect(fromFix.localityName, isNull);
      expect(fromFix.id, 'p2');
    });

    test('is chosen with its own name and point (AC-LOC-02)', () {
      final choice = _gym.toChoice(chosenAt: _now);

      expect(choice.place.customName, 'Gym');
      expect(choice.point, _gym.point);
      expect(choice.chosenAt, _now);
    });
  });

  group('saving a place (LOC-02.1)', () {
    test('needs a name for an Other place', () {
      expect(savePlaceProblem([], SavedLocationLabel.other, '  '), SavePlaceProblem.nameRequired);
      expect(savePlaceProblem([], SavedLocationLabel.other, 'Gym'), isNull);
    });

    test('refuses a name another place has, whatever its case', () {
      expect(
        savePlaceProblem([_home, _gym], SavedLocationLabel.other, ' gym '),
        SavePlaceProblem.nameTaken,
      );
    });

    test('names Home and Work by their label, so any name typed for them is ignored', () {
      expect(savePlaceProblem([_gym], SavedLocationLabel.home, 'Gym'), isNull);
    });

    test('keeps at most 10 places, but Home or Work replaces the one already saved', () {
      final full = [
        _home,
        for (var n = 0; n < 9; n++)
          SavedPlace(
            id: 'o$n',
            name: PlaceName.other('Place $n'),
            point: _gym.point,
            localityId: null,
            localityName: null,
          ),
      ];

      expect(
        savePlaceProblem(full, SavedLocationLabel.other, 'Eleventh'),
        SavePlaceProblem.tooMany,
      );
      expect(savePlaceProblem(full, SavedLocationLabel.work, ''), SavePlaceProblem.tooMany);
      expect(savePlaceProblem(full, SavedLocationLabel.home, ''), isNull);
      expect(savePlaceProblem(full.sublist(1), SavedLocationLabel.other, 'Tenth'), isNull);
    });

    test('Home replaces Home; Other places add up', () {
      const newHome = SavedPlace(
        id: 'place-home-2',
        name: PlaceName.home(),
        point: GeoPoint(12.97, 77.64),
        localityId: null,
        localityName: 'Indiranagar',
      );

      expect(withPlace([_home, _gym], newHome), [_gym, newHome]);
      expect(withPlace([_home], _gym), [_home, _gym]);
    });
  });

  group('what the phone keeps (LOC-01.8: versioned, on the device only)', () {
    test('is nothing on a fresh install', () {
      final stored = StoredLocation.decode(null);

      expect(stored.lastUsed, isNull);
      expect(stored.savedPlaces, isEmpty);
    });

    test(
      'keeps every kind of choice and saved place with the API-30.1 names, and reads them back',
      () {
        final choices = <Choice>[
          _koramangala,
          _fix(isInServiceRegion: null),
          _gym.toChoice(chosenAt: _now),
        ];

        for (final choice in choices) {
          final kept = StoredLocation(
            lastUsed: choice,
            isChosenThisSession: true,
            savedPlaces: const [_home, _gym],
          ).encode();
          final read = StoredLocation.decode(kept);

          expect(read.encode(), kept);
          expect(read.isChosenThisSession, isFalse, reason: 'a new start: last used');
        }
        expect(jsonDecode(StoredLocation.nothing.encode()), {
          'version': 1,
          'lastUsed': null,
          'savedPlaces': <Object>[],
        });
        expect((jsonDecode(_stored(null).copyWithPlaces([_gym]).encode()) as Map)['savedPlaces'], [
          {
            'id': 'place-gym',
            'label': 'OTHER',
            'customName': 'Gym',
            'point': {'lat': 12.912, 'lon': 77.638},
            'localityId': null,
            'localityName': null,
          },
        ]);
      },
    );

    test(
      "keeps a fix's nearest served area, and the fix without one that doesn't fit (ST-119)",
      () {
        final outside = CurrentChoice(
          point: const GeoPoint(12.741, 77.825),
          localityId: null,
          chosenAt: _now,
          isApproximate: false,
          isInServiceRegion: false,
          nearestServedArea: ServedArea(locality: _richmondTown.locality, distanceKm: 14),
        ).toJson();
        ServedArea? nearestOf(Map<String, Object?> kept) =>
            (Choice.tryParse(kept)! as CurrentChoice).nearestServedArea;

        final nearest = nearestOf(outside)!;
        expect((nearest.locality.id, nearest.locality.name), ('loc-9', 'Richmond Town'));
        expect((nearest.locality.centroid, nearest.distanceKm), (const GeoPoint(12.963, 77.6), 14));
        expect(nearestOf({...outside, 'nearestServedArea': 'Sarjapura'}), isNull);
        expect(nearestOf(_fix().toJson()..remove('nearestServedArea')), isNull);
      },
    );

    test('keeps the time in UTC', () {
      final local = DateTime(2026, 12, 7, 15, 30);
      final kept = _stored(_gym.toChoice(chosenAt: local)).encode();

      expect(StoredLocation.decode(kept).lastUsed!.chosenAt, local.toUtc());
    });

    for (final (what, kept) in [
      ('not JSON', '{'),
      ('JSON null', 'null'),
      ('another version', jsonEncode({'version': 2, 'lastUsed': null, 'savedPlaces': <Object>[]})),
      ('no version', jsonEncode({'lastUsed': null})),
    ]) {
      test('starts afresh from $what', () {
        final stored = StoredLocation.decode(kept);

        expect(stored.lastUsed, isNull);
        expect(stored.savedPlaces, isEmpty);
      });
    }
  });

  group('kept data this version does not understand is dropped, never trusted', () {
    final valid = _koramangala.toJson();

    for (final (what, lastUsed) in <(String, Object?)>[
      ('no choice', null),
      ('a choice that is not an object', 'Koramangala'),
      ('an unknown source', {...valid, 'source': 'MAP_PIN'}),
      // Kept by a build before DEC-016 removed the centre; never released, but never trusted.
      ('the Bengaluru centre', {...valid, 'source': 'CENTRE'}),
      (
        'a point that is not a number',
        {
          ...valid,
          'point': {'lat': '12.9', 'lon': 77.6},
        },
      ),
      ('no point', {...valid, 'point': null}),
      ('a locality id that is not text', {...valid, 'localityId': 7}),
      ('no time', {...valid, 'chosenAt': 1}),
      ('a time that is not a time', {...valid, 'chosenAt': 'yesterday'}),
      ('a locality without a name', {...valid, 'label': null}),
      ('a fix without its accuracy', {..._fix().toJson(), 'isApproximate': 'no'}),
      ('a fix without its region', {..._fix().toJson()}..remove('isInServiceRegion')),
      (
        'a saved place of no label',
        {
          ..._gym.toChoice(chosenAt: _now).toJson(),
          'place': {'label': 'SCHOOL', 'customName': 'x'},
        },
      ),
      (
        'a saved Other place without a name',
        {
          ..._gym.toChoice(chosenAt: _now).toJson(),
          'place': {'label': 'OTHER', 'customName': null},
        },
      ),
      (
        'a saved Home place with a name',
        {
          ..._home.toChoice(chosenAt: _now).toJson(),
          'place': {'label': 'HOME', 'customName': 'Mine'},
        },
      ),
    ]) {
      test('drops a last-used origin with $what, keeping the saved places', () {
        final stored = _decode({
          'version': 1,
          'lastUsed': lastUsed,
          'savedPlaces': [_home.toJson()],
        });

        expect(stored.lastUsed, isNull);
        expect(stored.savedPlaces.single.id, 'place-home');
      });
    }

    test('keeps the saved places it understands and drops the rest', () {
      final home = _home.toJson();
      final stored = _decode({
        'version': 1,
        'lastUsed': null,
        'savedPlaces': [
          home,
          _gym.toJson(),
          {...home, 'label': 'WORK'},
          null,
          'Home',
          {...home, 'id': 3},
          {...home, 'point': null},
          {...home, 'localityId': <String, Object>{}},
          {...home, 'localityName': 5},
          {...home, 'label': 'OTHER'},
          {...home, 'label': 'OTHER', 'customName': '   '},
        ],
      });

      expect(stored.savedPlaces.map((place) => place.name.label), [
        SavedLocationLabel.home,
        SavedLocationLabel.other,
        SavedLocationLabel.work,
      ]);
    });

    test(
      "keeps places beyond today's LOC-02.1 limits, which a build with other limits may have saved",
      () {
        final stored = _decode({
          'version': 1,
          'lastUsed': null,
          'savedPlaces': [
            for (var n = 0; n < 12; n++)
              {
                ..._gym.toJson(),
                'id': 'place-$n',
                'customName': 'Place number $n, kept with a name over 40 characters',
              },
          ],
        });

        expect(stored.savedPlaces, hasLength(12));
        expect(
          stored.savedPlaces.last.name.customName,
          'Place number 11, kept with a name over 40 characters',
        );
        expect(
          savePlaceProblem(stored.savedPlaces, SavedLocationLabel.other, 'One more'),
          SavePlaceProblem.tooMany,
        );
      },
    );

    test('reads no saved places when they are not a list', () {
      final stored = _decode({
        'version': 1,
        'lastUsed': null,
        'savedPlaces': {'home': _home.toJson()},
      });

      expect(stored.savedPlaces, isEmpty);
    });
  });
}

extension on StoredLocation {
  StoredLocation copyWithPlaces(List<SavedPlace> places) =>
      StoredLocation(lastUsed: lastUsed, isChosenThisSession: false, savedPlaces: places);
}
