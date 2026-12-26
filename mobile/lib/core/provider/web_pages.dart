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

  /// The part of a business's profile that closes it (ST-071).
  static Uri businessStatus(String businessId) =>
      businessProfile(businessId).replace(fragment: 'operational-status');

  /// A part of a branch's page (ST-053 slice c1), where what a customer reported is changed
  /// (ST-071).
  static Uri branch(String businessId, String branchId, BranchSection section) =>
      _page(_branchPath(businessId, branchId)).replace(fragment: section.anchor);

  /// One product or service of a branch (ST-053 slice e).
  static Uri offer(String businessId, String branchId, String offerId) =>
      _page('${_branchPath(businessId, branchId)}/catalog/${Uri.encodeComponent(offerId)}');

  /// One claim, with its evidence (ST-053 slice f).
  static Uri claim(String claimId) => _page('/provider/claims/${Uri.encodeComponent(claimId)}');

  static String _branchPath(String businessId, String branchId) =>
      '/provider/b/${Uri.encodeComponent(businessId)}/branches/${Uri.encodeComponent(branchId)}';

  static Uri _page(String path) => Uri.parse('$webBaseUrl$path');
}

/// The parts of a branch's web page that a link opens at.
enum BranchSection {
  contacts('branch-contacts'),
  location('branch-location'),
  area('branch-area');

  const BranchSection(this.anchor);

  final String anchor;
}
