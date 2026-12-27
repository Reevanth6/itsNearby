import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_client.dart';

// Share's text (design ST-043 §5, ST-066 §5, DEC-044; UX review §10; security review ST-043 S-2,
// S-4): two lines, "{name} · {category} · {locality}" and the web's profile URL. Built from those
// narrow values only, never the whole branch, so a later change can't add a phone, an address or a
// point (ADR-12: the receiver may not be signed in; LOC-05).

/// A URL slug as the API writes them: lowercase ASCII words joined by single hyphens (the web's
/// `isSlug`).
final _slug = RegExp(r'^[a-z0-9]+(?:-[a-z0-9]+)*$');
final _uuid = RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$');
final _whitespace = RegExp(r'\s+');
const _https = 'https';

/// The locales the web site routes (`/en`, `/kn`); any other app locale links to English.
const _siteLanguages = {'en', 'kn'};
const _defaultSiteLanguage = 'en';

/// The web site's https origin, checked once: null hides Share (architect ST-043 §9).
final shareOriginProvider = Provider<String?>((ref) => shareOriginOf(webBaseUrl));

/// [webUrl] as `https://host[:port]` when it is an https origin with no path, query, fragment or
/// user; otherwise null, as for a development build's local web site (`http://10.0.2.2:3000`).
String? shareOriginOf(String webUrl) {
  final uri = Uri.tryParse(webUrl);
  if (uri == null || uri.scheme != _https || uri.host.isEmpty || uri.userInfo.isNotEmpty) {
    return null;
  }
  if ((uri.path.isNotEmpty && uri.path != '/') || uri.hasQuery || uri.hasFragment) return null;
  return uri.replace(path: '').toString();
}

/// The text to share, of a business or of its [item], or null when a slug or an id is not of its
/// form (Share is then hidden). [languageCode] is the app's, for the URL's locale (one the web site
/// routes, else English); an empty or missing part is left out with its separator, and line breaks
/// in a name become spaces, so the text stays two lines.
String? shareTextOf({
  required String origin,
  required String languageCode,
  required String name,
  required String slug,
  required String id,
  ({String? slug, String id})? item,
  String? category,
  String? locality,
}) {
  if (!_slug.hasMatch(slug) || !_uuid.hasMatch(id)) return null;
  final itemPath = item == null ? '' : _itemPathOf(item);
  if (itemPath == null) return null;
  final title = [name, category, locality].nonNulls
      .map((part) => part.replaceAll(_whitespace, ' ').trim())
      .where((part) => part.isNotEmpty)
      .join(' · ');
  final siteLanguage = _siteLanguages.contains(languageCode) ? languageCode : _defaultSiteLanguage;
  return '$title\n$origin/$siteLanguage/b/$slug-$id$itemPath';
}

/// "/o/{slug}-{id}", or the id alone for an item whose title gives no slug; null when either isn't
/// of its form.
String? _itemPathOf(({String? slug, String id}) item) {
  final slug = item.slug;
  if (!_uuid.hasMatch(item.id) || (slug != null && !_slug.hasMatch(slug))) return null;
  return '/o/${[?slug, item.id].join('-')}';
}
