import '../profile/contact_links.dart';

// What a first-party result card offers to reach its branch (design ST-043 §4, ADR-12, DEC-033,
// API-21.0, LOC-05.1), from the card's own fields in the search answer: the web's
// `cardContactOf`. A potential seller and a permanently closed business offer nothing (03 §4.7,
// DEC-034).

const _potentialSeller = 'POTENTIAL_SELLER';
const _permanentlyClosed = 'PERMANENTLY_CLOSED';
const _serviceAreaOnly = 'SERVICE_AREA_ONLY';
const _signInRequired = 'SIGN_IN_REQUIRED';
const _available = 'AVAILABLE';

class CardContact {
  const CardContact({
    required this.isSignInRequired,
    required this.hasDirections,
    this.hasPhone = true,
    this.callNumber,
  });

  /// A guest, or a user the API still answers as one: sign-in buttons only.
  final bool isSignInRequired;

  /// There is a number to call, though a guest isn't told which (BUG-035).
  final bool hasPhone;

  /// The primary phone, E.164 only (security review ST-043 S-4); null for a guest or when the API
  /// sent none or another form.
  final String? callNumber;

  /// Directions opens from the card after the profile's point is read; never for a service area.
  final bool hasDirections;
}

/// The card's contact offer, or null when it has none.
CardContact? cardContactOf(Map<String, dynamic> card) {
  if (card['resultKind'] == _potentialSeller) return null;
  if (card['operationalStatus'] == _permanentlyClosed) return null;
  // A service area never has Directions, even behind sign-in (LOC-05.1).
  final isServiceArea = card['locationType'] == _serviceAreaOnly;
  final access = card['contactAccess'];
  if (access == _signInRequired) {
    return CardContact(
      isSignInRequired: true,
      hasDirections: !isServiceArea,
      // Absent from an older API: it may have one.
      hasPhone: card['hasPhone'] != false,
    );
  }
  if (access != _available) return null;
  final phone = card['primaryPhone'];
  return CardContact(
    isSignInRequired: false,
    callNumber: phone is String && isDialable(phone) ? phone : null,
    hasDirections: !isServiceArea && card['directionsAvailable'] == true,
  );
}
