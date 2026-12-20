import '../api_client.dart';

/// The provider pages of the web dashboard the app opens in the browser (ST-054 design §9.1,
/// AC-W1). Only pages the web has built are here (AC-W2): branch pages (ST-053 slice c) and
/// offers (slice e) join when they exist. No token or phone number ever goes in these URLs.
abstract final class ProviderWebPages {
  /// Create a business or claim one (ST-053 slice f).
  static Uri onboarding() => _page('/provider/onboarding');

  /// A business's overview (ST-053 slice b).
  static Uri business(String businessId) => _page('/provider/b/${Uri.encodeComponent(businessId)}');

  /// A business's profile, where its owner closes it for a while or for good (API-40.15).
  static Uri businessProfile(String businessId) =>
      _page('/provider/b/${Uri.encodeComponent(businessId)}/profile');

  /// One claim, with its evidence (ST-053 slice f).
  static Uri claim(String claimId) => _page('/provider/claims/${Uri.encodeComponent(claimId)}');

  static Uri _page(String path) => Uri.parse('$webBaseUrl$path');
}
