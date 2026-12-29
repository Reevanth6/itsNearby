import '../error_reporting.dart';
import '../offers/offer_reader.dart';
import '../search/search_values.dart';
import 'public_branch.dart';

// API-21.1's answer read field by field, as the web's PublicBranch (CS-17): an answer of another
// shape is a FormatException naming the field, never its value. LOC-05 and ADR-12 hold here
// whatever the API sends: a service area has no point, and a guest's answer no contact.
// A status word this version doesn't know, from an API newer than the phone's app, is reported and
// never takes the page away (BUG-047).

const _contactAvailable = 'AVAILABLE';
const _contactSignInRequired = 'SIGN_IN_REQUIRED';
const _managed = 'MANAGED';
const _unmanaged = 'UNMANAGED';
const _managementStatuses = {_managed, _unmanaged, 'NEVER_MANAGED'};
const _isoWeekdays = 7;

/// "HH:mm" in Asia/Kolkata; "24:00" ends the day.
final _clockTime = RegExp(r'^(([01]\d|2[0-3]):[0-5]\d|24:00)$');

/// "YYYY-MM-DD".
final _calendarDate = RegExp(r'^\d{4}-\d{2}-\d{2}$');

/// [json] as a [PublicBranch]; a [FormatException] naming the first field of another shape.
PublicBranch publicBranchOf(Map<String, dynamic> json) {
  final locationType = _named(LocationType.values, json, 'locationType');
  final contactAccess = _field<String>(json, 'contactAccess');
  if (contactAccess != _contactAvailable && contactAccess != _contactSignInRequired) {
    throw const FormatException('PublicBranch.contactAccess');
  }
  final isContactAvailable = contactAccess == _contactAvailable;
  final management = _field<String>(json, 'managementStatus');
  if (!_managementStatuses.contains(management)) _reportUnknown('managementStatus');
  return PublicBranch(
    id: _text(json, 'id'),
    slug: _text(json, 'slug'),
    name: _text(json, 'name'),
    nameKn: _optionalText(json, 'nameKn'),
    businessName: _text(json, 'businessName'),
    businessNameKn: _optionalText(json, 'businessNameKn'),
    description: _optionalText(json, 'description'),
    categories: _list(json, 'categories', _categoryOf),
    locationType: locationType,
    place: _placeOf(json, locationType),
    serviceArea: _serviceAreaOf(json['serviceArea']),
    // Absent for every other business (ST-114).
    isStay: json['isStay'] == true,
    contacts: _contactsOf(json, isContactAvailable: isContactAvailable),
    isContactAvailable: isContactAvailable,
    isDirectionsAvailable:
        _field<bool>(json, 'directionsAvailable') && locationType != LocationType.serviceAreaOnly,
    hours: _hoursOf(_field<Map<String, dynamic>>(json, 'hours')),
    liveStatus: _liveStatusOf(json['liveStatus']),
    isVerifiedProvider: _field<bool>(json, 'isVerifiedProvider'),
    isManaged: management == _managed,
    isUnmanaged: management == _unmanaged,
    // Whether it is open now is the API's own word, in hours.
    operationalStatus:
        _knownWord(OperationalStatus.values, json, 'operationalStatus') ?? OperationalStatus.active,
    // Absent from an older API: it may have one.
    hasPhone: json['hasPhone'] != false,
    // Absent from an older API: it has none.
    hasWebsite: json['hasWebsite'] == true,
    website: _websiteOf(json, isContactAvailable: isContactAvailable),
    offersPreview: offersPreviewOf(json['offersPreview']),
  );
}

/// LOC-05 on the phone: a service area's point is never kept, whatever the API sends.
PublicPlace? _placeOf(Map<String, dynamic> json, LocationType locationType) {
  final value = _field<Map<String, dynamic>?>(json, 'publicLocation');
  if (value == null) return null;
  if (locationType == LocationType.serviceAreaOnly) {
    _report("A service area's profile carried a point; it is not kept");
    return null;
  }
  final lat = _field<num>(value, 'lat');
  final lon = _field<num>(value, 'lon');
  if (!lat.isFinite || !lon.isFinite) throw const FormatException('PublicBranch.publicLocation');
  return PublicPlace(
    lat: lat.toDouble(),
    lon: lon.toDouble(),
    addressText: _optionalText(value, 'addressText'),
  );
}

ServiceArea? _serviceAreaOf(Object? value) {
  if (value == null) return null;
  if (value is! Map<String, dynamic>) throw const FormatException('PublicBranch.serviceArea');
  final radius = _field<int?>(value, 'approxRadiusKm');
  if (radius != null && radius < 0) throw const FormatException('PublicBranch.serviceArea');
  return ServiceArea(
    localityNames: _list(value, 'localityNames', (name) => _isText(name) ? name as String : null),
    approxRadiusKm: radius,
  );
}

/// ADR-12 on the phone: a guest's answer never shows a contact, whatever the API sends.
List<PublicContact> _contactsOf(Map<String, dynamic> json, {required bool isContactAvailable}) {
  final contacts = _list(json, 'contacts', _contactOf);
  if (isContactAvailable || contacts.isEmpty) return contacts;
  _report("A guest's profile carried contacts; they are not kept");
  return const [];
}

/// The website staff approved (ST-121, DEC-107): as a contact, never in a guest's answer, and only
/// an https page, so that a tap never opens another app.
Uri? _websiteOf(Map<String, dynamic> json, {required bool isContactAvailable}) {
  final sent = _optionalText(json, 'website');
  if (sent == null) return null;
  if (!isContactAvailable) {
    _report("A guest's profile carried a website; it is not kept");
    return null;
  }
  final website = Uri.tryParse(sent);
  if (website != null && website.isScheme('https') && website.host.isNotEmpty) return website;
  _report('PublicBranch.website: not an https page');
  return null;
}

ProfileHours _hoursOf(Map<String, dynamic> json) {
  final nextChange = _field<Map<String, dynamic>?>(json, 'nextChange');
  return ProfileHours(
    regular: _list(json, 'regular', _weeklyOf),
    special: _list(json, 'special', _specialOf),
    openNow: _field<bool?>(json, 'openNow'),
    nextChange: nextChange == null
        ? null
        : HoursChange(
            at: _moment(nextChange, 'at'),
            isOpenAfter: _field<bool>(nextChange, 'isOpenAfter'),
          ),
  );
}

LiveStatus? _liveStatusOf(Object? value) {
  if (value == null) return null;
  if (value is! Map<String, dynamic>) throw const FormatException('PublicBranch.liveStatus');
  final status = _knownWord(LiveStatusValue.values, value, 'status');
  if (status == null) return null;
  return LiveStatus(
    status: status,
    isCurrent: _field<bool>(value, 'isCurrent'),
    expiresAt: _moment(value, 'expiresAt'),
    setAt: switch (value['setAt']) {
      final String sent => DateTime.tryParse(sent),
      _ => null,
    },
  );
}

ProfileCategory? _categoryOf(Object? value) => switch (value) {
  {'name': final String name} when name.isNotEmpty => ProfileCategory(
    name: name,
    nameKn: _textOrNull(value['nameKn']),
  ),
  _ => null,
};

PublicContact? _contactOf(Object? value) {
  if (value is! Map<String, dynamic>) return null;
  final kind = byApiName(ContactKind.values, value['kind']);
  final text = value['value'];
  final isPrimary = value['isPrimary'];
  if (kind == null || !_isText(text) || isPrimary is! bool) return null;
  return PublicContact(kind: kind, value: text as String, isPrimary: isPrimary);
}

WeeklyHours? _weeklyOf(Object? value) => switch (value) {
  {
    'scheduleKind': final String kind,
    'dayOfWeek': final int day,
    'opensAt': final String opensAt,
    'closesAt': final String closesAt,
  }
      when day >= 1 && day <= _isoWeekdays && _isClockTime(opensAt) && _isClockTime(closesAt) =>
    WeeklyHours(scheduleKind: kind, dayOfWeek: day, opensAt: opensAt, closesAt: closesAt),
  _ => null,
};

SpecialHours? _specialOf(Object? value) => switch (value) {
  {'dateFrom': final String from, 'dateTo': final String to, 'kind': final String kind}
      when _calendarDate.hasMatch(from) &&
          _calendarDate.hasMatch(to) &&
          _isOptionalClockTime(value['opensAt']) &&
          _isOptionalClockTime(value['closesAt']) =>
    SpecialHours(
      dateFrom: from,
      dateTo: to,
      kind: kind,
      opensAt: value['opensAt'] as String?,
      closesAt: value['closesAt'] as String?,
      note: _textOrNull(value['note']),
    ),
  _ => null,
};

/// A list field: absent or of another type is an error; an item of another shape is left out and
/// reported, as a search card is.
List<T> _list<T extends Object>(
  Map<String, dynamic> json,
  String key,
  T? Function(Object? item) read,
) {
  final items = _field<List<dynamic>>(json, key);
  final kept = <T>[...items.map(read).nonNulls];
  if (kept.length < items.length) {
    _report('PublicBranch.$key: ${items.length - kept.length} left out');
  }
  return kept;
}

T _named<T extends ApiNamed>(List<T> values, Map<String, dynamic> json, String key) =>
    byApiName(values, json[key]) ?? (throw FormatException('PublicBranch.$key'));

/// The value a word names; null, and reported, for a word this version doesn't know.
T? _knownWord<T extends ApiNamed>(List<T> values, Map<String, dynamic> json, String key) {
  final value = byApiName(values, _field<String>(json, key));
  if (value == null) _reportUnknown(key);
  return value;
}

T _field<T>(Map<String, dynamic> json, String key) {
  final value = json[key];
  if (value is T) return value;
  throw FormatException('PublicBranch.$key');
}

String _text(Map<String, dynamic> json, String key) {
  final value = _field<String>(json, key);
  if (value.isEmpty) throw FormatException('PublicBranch.$key');
  return value;
}

String? _optionalText(Map<String, dynamic> json, String key) =>
    _textOrNull(_field<String?>(json, key));

DateTime _moment(Map<String, dynamic> json, String key) =>
    DateTime.tryParse(_field<String>(json, key)) ?? (throw FormatException('PublicBranch.$key'));

bool _isText(Object? value) => value is String && value.isNotEmpty;

String? _textOrNull(Object? value) => _isText(value) ? value as String : null;

bool _isClockTime(String value) => _clockTime.hasMatch(value);

bool _isOptionalClockTime(Object? value) =>
    value == null || (value is String && _isClockTime(value));

void _reportUnknown(String key) => _report('PublicBranch.$key: a word this version does not know');

void _report(String what) =>
    reportError(FormatException(what), StackTrace.current, 'while reading a branch profile');
