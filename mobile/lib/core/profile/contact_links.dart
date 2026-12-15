import 'public_branch.dart';

// What a signed-in user's Call, WhatsApp and Directions open (design ST-043 §4, ADR-12, ADR-13.3),
// built only from well-formed values (security review ST-043 S-4): a number the API sent in another
// form, or a point that isn't finite, is not offered.

/// An Indian number in E.164: +91 and 10 digits (mobiles and landlines alike).
final _indianNumber = RegExp(r'^\+91(\d{5})(\d{5})$');

/// The number to call: the primary PHONE, else the first PHONE; null when none is well formed.
String? callNumberOf(PublicBranch branch) {
  final phones = [
    for (final contact in branch.contacts)
      if (contact.kind == ContactKind.phone && isDialable(contact.value)) contact,
  ];
  if (phones.isEmpty) return null;
  return phones.firstWhere((contact) => contact.isPrimary, orElse: () => phones.first).value;
}

/// The first well-formed WHATSAPP number; null when there is none.
String? whatsAppNumberOf(PublicBranch branch) {
  for (final contact in branch.contacts) {
    if (contact.kind == ContactKind.whatsApp && isDialable(contact.value)) return contact.value;
  }
  return null;
}

/// The point Directions leads to: a storefront's or hybrid's public point, when the API offers
/// Directions to this caller; never a service area's (LOC-05.1).
PublicPlace? directionsPointOf(PublicBranch branch) {
  final place = branch.place;
  if (!branch.isDirectionsAvailable || place == null) return null;
  return place;
}

bool isDialable(String number) => _indianNumber.hasMatch(number);

Uri telUri(String number) => Uri(scheme: 'tel', path: number);

/// wa.me takes the digits without "+": it reveals only the business's own public number.
Uri whatsAppUri(String number) => Uri.https('wa.me', '/${number.substring(1)}');

/// `geo:` lets the user's own maps app open at the point (ADR-13.3; architect ST-043 §9).
Uri geoUri(PublicPlace place) =>
    Uri.parse('geo:${place.lat},${place.lon}?q=${place.lat},${place.lon}');

/// The web's link, for a phone with no app that takes `geo:`: no key, no SDK, no embed.
Uri mapsWebUri(PublicPlace place) => Uri.https('www.google.com', '/maps/dir/', {
  'api': '1',
  'destination': '${place.lat},${place.lon}',
});

/// "+919845012345" as "+91 98450 12345" (UX review ST-043 §10).
String groupedNumber(String number) {
  final match = _indianNumber.firstMatch(number)!;
  return '+91 ${match[1]} ${match[2]}';
}

/// The digits as a screen reader should say them, one by one in their groups ("9 8 4 5 0, 1 2 3 4
/// 5"), never as one large number; +91 left out, as people say it.
String spokenNumber(String number) {
  final match = _indianNumber.firstMatch(number)!;
  return [match[1]!, match[2]!].map((group) => group.split('').join(' ')).join(', ');
}
