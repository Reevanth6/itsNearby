import '../offers/public_offer.dart';
import '../search/search_values.dart';

// API-21.1 PublicBranchDto, the part the profile screen shows (SCR-MC-07, design ST-043 §3); read
// by public_branch_reader.dart.

enum LocationType with ApiNamed {
  storefront('STOREFRONT'),
  serviceAreaOnly('SERVICE_AREA_ONLY'),
  hybrid('HYBRID');

  const LocationType(this.apiName);

  @override
  final String apiName;
}

/// 01 §4.6, DEC-034: a closed business keeps its page. The API never shows a suspended one.
enum OperationalStatus with ApiNamed {
  active('ACTIVE'),
  temporarilyClosed('TEMPORARILY_CLOSED'),
  permanentlyClosed('PERMANENTLY_CLOSED');

  const OperationalStatus(this.apiName);

  @override
  final String apiName;
}

/// 01 §4.7: the status a provider sets for a while.
enum LiveStatusValue with ApiNamed {
  available('AVAILABLE'),
  busy('BUSY'),
  unavailable('UNAVAILABLE');

  const LiveStatusValue(this.apiName);

  @override
  final String apiName;
}

enum ContactKind with ApiNamed {
  phone('PHONE'),
  whatsApp('WHATSAPP'),
  email('EMAIL');

  const ContactKind(this.apiName);

  @override
  final String apiName;
}

/// The schedule rows that decide open now (01 §4.6): OPENING, or SERVICE when there are none.
const openingSchedule = 'OPENING';
const serviceSchedule = 'SERVICE';

/// Never decides open now; shown apart as emergency service (01 §4.6).
const emergencySchedule = 'EMERGENCY';

/// Special-hours kinds with their own text; any other kind reads as closed.
const specialHoursKind = 'SPECIAL_HOURS';
const emergencyOnlyKind = 'EMERGENCY_ONLY';

class ProfileCategory {
  const ProfileCategory({required this.name, this.nameKn});

  final String name;
  final String? nameKn;
}

/// A storefront's public point and address (LOC-05: never a service area's).
class PublicPlace {
  const PublicPlace({required this.lat, required this.lon, this.addressText});

  final double lat;
  final double lon;
  final String? addressText;
}

/// Where a service-area provider works, generalized: locality names and whole km only.
class ServiceArea {
  const ServiceArea({required this.localityNames, this.approxRadiusKm});

  final List<String> localityNames;
  final int? approxRadiusKm;
}

class PublicContact {
  const PublicContact({required this.kind, required this.value, required this.isPrimary});

  final ContactKind kind;
  final String value;
  final bool isPrimary;
}

/// A weekly row: ISO day (1 = Monday), "HH:mm" in Asia/Kolkata, "24:00" ends the day.
class WeeklyHours {
  const WeeklyHours({
    required this.scheduleKind,
    required this.dayOfWeek,
    required this.opensAt,
    required this.closesAt,
  });

  final String scheduleKind;
  final int dayOfWeek;
  final String opensAt;
  final String closesAt;
}

/// A holiday, closure or special opening: dates "YYYY-MM-DD", both ends included.
class SpecialHours {
  const SpecialHours({
    required this.dateFrom,
    required this.dateTo,
    required this.kind,
    this.opensAt,
    this.closesAt,
    this.note,
  });

  final String dateFrom;
  final String dateTo;
  final String kind;
  final String? opensAt;
  final String? closesAt;
  final String? note;
}

class HoursChange {
  const HoursChange({required this.at, required this.isOpenAfter});

  final DateTime at;
  final bool isOpenAfter;
}

/// [openNow] null: hours not provided. [nextChange] null: nothing changes within a year.
class ProfileHours {
  const ProfileHours({
    required this.regular,
    required this.special,
    required this.openNow,
    required this.nextChange,
  });

  final List<WeeklyHours> regular;
  final List<SpecialHours> special;
  final bool? openNow;
  final HoursChange? nextChange;
}

/// The last status the provider set; an expired one is still sent, never current (PROV-06.1).
class LiveStatus {
  const LiveStatus({
    required this.status,
    required this.isCurrent,
    required this.expiresAt,
    this.setAt,
  });

  final LiveStatusValue status;
  final bool isCurrent;
  final DateTime expiresAt;
  final DateTime? setAt;
}

class PublicBranch {
  const PublicBranch({
    required this.id,
    required this.slug,
    required this.name,
    required this.businessName,
    required this.categories,
    required this.locationType,
    required this.contacts,
    required this.isContactAvailable,
    required this.isDirectionsAvailable,
    required this.hours,
    required this.isVerifiedProvider,
    required this.isManaged,
    required this.isUnmanaged,
    required this.operationalStatus,
    required this.offersPreview,
    this.hasPhone = true,
    this.hasWebsite = false,
    this.website,
    this.nameKn,
    this.businessNameKn,
    this.description,
    this.place,
    this.serviceArea,
    this.liveStatus,
    this.isStay = false,
  });

  final String id;
  final String slug;
  final String name;
  final String? nameKn;
  final String businessName;
  final String? businessNameKn;
  final String? description;

  /// The primary category first.
  final List<ProfileCategory> categories;
  final LocationType locationType;
  final PublicPlace? place;
  final ServiceArea? serviceArea;

  /// A PG, hostel or service apartment (ST-114): an area-only one is where people live.
  final bool isStay;

  /// Empty unless [isContactAvailable] (ADR-12, API-21.0).
  final List<PublicContact> contacts;

  /// There is a number to call, though a guest isn't told which (BUG-035).
  final bool hasPhone;

  /// There is a website that staff approved, though a guest isn't told which (ST-121).
  final bool hasWebsite;

  /// That website, an https page; null unless [isContactAvailable].
  final Uri? website;

  /// `contactAccess` AVAILABLE: the API answered a signed-in user with the consents.
  final bool isContactAvailable;
  final bool isDirectionsAvailable;
  final ProfileHours hours;
  final LiveStatus? liveStatus;
  final bool isVerifiedProvider;

  /// Someone runs it now: false for an unmanaged listing, and for one nobody has managed yet.
  final bool isManaged;

  /// V2-LIF-03.1: no live status, and a notice that details may be out of date.
  final bool isUnmanaged;
  final OperationalStatus operationalStatus;

  /// What it sells, the last confirmed first (ST-066).
  final OffersPreview offersPreview;
}
