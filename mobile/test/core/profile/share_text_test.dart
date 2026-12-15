import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/share_text.dart';

import '../../support/branch_profile.dart';

const _origin = 'https://example.test';
const _slug = 'sri-ganesh-electricals-koramangala';

/// Share's text and the web origin it links to (design ST-043 §5, DEC-044, UX review §10,
/// architect §9; security review S-2, S-4).
void main() {
  String? textOf({
    String name = 'Sri Ganesh Electricals',
    String slug = _slug,
    String id = branchId,
    String? category = 'Electricians',
    String? locality,
    String languageCode = 'en',
  }) => shareTextOf(
    origin: _origin,
    languageCode: languageCode,
    name: name,
    slug: slug,
    id: id,
    category: category,
    locality: locality,
  );

  group('the web origin', () {
    test('is an https origin, without a trailing slash', () {
      expect(shareOriginOf('https://example.test'), 'https://example.test');
      expect(shareOriginOf('https://example.test/'), 'https://example.test');
      expect(shareOriginOf('https://example.test:8443'), 'https://example.test:8443');
    });

    test('is nothing else, so Share is hidden (§9)', () {
      for (final url in [
        'http://10.0.2.2:3000',
        'http://example.test',
        'https://example.test/en',
        'https://example.test?x=1',
        'https://example.test#top',
        'https://user@example.test',
        'https://',
        'javascript:alert(1)',
        '',
        'https://[',
      ]) {
        expect(shareOriginOf(url), isNull, reason: url);
      }
    });

    test("is hidden in the tests' build, which has the local web site", () {
      final container = ProviderContainer();
      addTearDown(container.dispose);

      expect(container.read(shareOriginProvider), isNull);
    });
  });

  group('the text', () {
    test("is the name, category and locality, then the profile's URL in the app's language", () {
      expect(
        textOf(locality: 'Koramangala'),
        'Sri Ganesh Electricals · Electricians · Koramangala\n'
        '$_origin/en/b/$_slug-$branchId',
      );
      expect(
        textOf(name: 'ಶ್ರೀ ಗಣೇಶ್', category: null, languageCode: 'kn'),
        'ಶ್ರೀ ಗಣೇಶ್\n$_origin/kn/b/$_slug-$branchId',
      );
    });

    test("links a locale the web site doesn't route to English", () {
      for (final languageCode in ['en_IN', 'hi', '', '../x']) {
        expect(
          textOf(languageCode: languageCode),
          endsWith('$_origin/en/b/$_slug-$branchId'),
          reason: languageCode,
        );
      }
    });

    test('leaves out an empty part with its separator, and keeps to two lines', () {
      expect(
        textOf(name: 'Sri\nGanesh  Electricals', category: ' ', locality: 'HSR\r\nLayout'),
        'Sri Ganesh Electricals · HSR Layout\n$_origin/en/b/$_slug-$branchId',
      );
    });

    test('is not built from a slug or an id of another form (S-4)', () {
      for (final slug in ['', 'Sri-Ganesh', 'a--b', '-a', 'a/b', 'a\nb', 'javascript:x', 'a b']) {
        expect(textOf(slug: slug), isNull, reason: slug);
      }
      for (final id in ['', 'branch-1', '../x', '${branchId}x', branchId.toUpperCase()]) {
        expect(textOf(id: id), isNull, reason: id);
      }
    });
  });
}
