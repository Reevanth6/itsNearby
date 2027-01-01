import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

// API-21.1's answer for the profile tests (ST-043), as the API sends it for a guest.

/// What the API answered a guest, recorded by its own tests (BUG-047): "storefront", "serviceArea"
/// or "temporarilyClosed". `flutter test` runs in `mobile/`, which the path starts from.
Map<String, dynamic> recordedBranch(String name) {
  final recording = File('../backend/tests/fixtures/public-branch-answers.json').readAsStringSync();
  final {'answers': Map<String, dynamic> answers} = jsonDecode(recording) as Map<String, dynamic>;
  return answers[name] as Map<String, dynamic>;
}

const branchId = '01938a1e-0000-7000-8000-000000000001';

/// A managed storefront open on weekdays 9 to 6, with [changes] applied over the top level.
Map<String, Object?> branchAnswer({Map<String, Object?> changes = const {}}) => {
  'id': branchId,
  'businessId': '01938a1e-0000-7000-8000-0000000000b1',
  'slug': 'sri-ganesh-electricals-koramangala',
  'name': 'Sri Ganesh Electricals',
  'nameKn': 'ಶ್ರೀ ಗಣೇಶ್ ಎಲೆಕ್ಟ್ರಿಕಲ್ಸ್',
  'businessName': 'Sri Ganesh Electricals',
  'businessNameKn': null,
  'description': 'Wiring, fans and repairs since 1998.',
  'categories': [
    {'id': 'cat-1', 'name': 'Electricians', 'nameKn': 'ಎಲೆಕ್ಟ್ರಿಷಿಯನ್'},
    {'id': 'cat-2', 'name': 'Electrical shops', 'nameKn': null},
  ],
  'locationType': 'STOREFRONT',
  'publicLocation': {'lat': 12.935, 'lon': 77.624, 'addressText': '80 Feet Road, Koramangala'},
  'contacts': <Object>[],
  'contactAccess': 'SIGN_IN_REQUIRED',
  'directionsAvailable': true,
  'hours': weekdayHours(),
  'isVerifiedProvider': true,
  'verifiedAt': '2026-11-02T10:00:00Z',
  'managementStatus': 'MANAGED',
  'operationalStatus': 'ACTIVE',
  'ratingSummary': {'avg': null, 'count': 0, 'histogram': <int>[]},
  'media': <Object>[],
  'offersPreview': <Object>[],
  'lastUpdatedAt': '2026-12-10T10:00:00Z',
  ...changes,
};

/// Monday to Friday 09:00-18:00 (Asia/Kolkata), open now, closing at [nextChangeAt].
Map<String, Object?> weekdayHours({
  bool? openNow = true,
  String? nextChangeAt = '2026-12-15T12:30:00Z',
  bool isOpenAfter = false,
  List<Object?> special = const [],
}) => {
  'regular': [
    for (var day = 1; day <= 5; day++)
      {'scheduleKind': 'OPENING', 'dayOfWeek': day, 'opensAt': '09:00', 'closesAt': '18:00'},
  ],
  'special': special,
  'openNow': openNow,
  'nextChange': nextChangeAt == null ? null : {'at': nextChangeAt, 'isOpenAfter': isOpenAfter},
};

/// A service-area provider's location fields (LOC-05): localities and a radius, no point.
const serviceAreaChanges = {
  'locationType': 'SERVICE_AREA_ONLY',
  'publicLocation': null,
  'serviceArea': {
    'summary': 'Koramangala, HSR Layout',
    'localityNames': ['Koramangala', 'HSR Layout'],
    'approxRadiusKm': 6,
  },
  'directionsAvailable': false,
};

/// The website staff approved, as a signed-in user's answer has it (ST-121).
const websiteChanges = {'hasWebsite': true, 'website': 'https://sriganesh.example.in/shop'};

/// What a signed-in user with the consents gets: the contacts (API-21.0).
const signedInChanges = {
  'contactAccess': 'AVAILABLE',
  'contacts': [
    {'kind': 'PHONE', 'value': '+919845012345', 'isPrimary': true},
    {'kind': 'WHATSAPP', 'value': '+919845012345', 'isPrimary': false},
  ],
};

/// A stored session is restored through timers that no frame waits for, so `pumpAndSettle` alone
/// can stop before the signed-in answer is shown.
Future<void> settle(WidgetTester tester) async {
  for (var step = 0; step < 5; step++) {
    await tester.pump(const Duration(milliseconds: 20));
  }
  await tester.pumpAndSettle();
}
