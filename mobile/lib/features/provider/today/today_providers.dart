import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/shop_report.dart';
import '../../../core/session.dart';

/// The signed-in account; every provider read below depends on it, so another account (or a
/// sign-out) drops what the last one read and nothing of it is shown (security ST-054 S-3).
final providerAccountProvider = Provider<String?>(
  (ref) => switch (ref.watch(sessionProvider)) {
    SignedInSession(:final user) => user.id,
    _ => null,
  },
);

final myBusinessesProvider = FutureProvider.autoDispose<List<MyBusiness>>((ref) {
  ref.watch(providerAccountProvider);
  return ref.watch(providerApiProvider).myBusinesses();
});

final myClaimsProvider = FutureProvider.autoDispose<List<ClaimSummary>>((ref) {
  ref.watch(providerAccountProvider);
  return ref.watch(providerApiProvider).myClaims();
});

/// SCR-MP-03's claim (ST-054 m3), for the signed-in account only.
final claimProvider = FutureProvider.autoDispose.family<ProviderClaim, String>((ref, claimId) {
  ref.watch(providerAccountProvider);
  return ref.watch(providerApiProvider).claim(claimId);
});

/// Until when the team waits for an answer to a claim. Apart from [claimProvider], which the
/// claim's screen reads anew: Today holds this one (BUG-083). The list of claims doesn't carry the
/// date, so this is one more read, and only while the team waits for an answer.
final claimDeadlineProvider = FutureProvider.autoDispose.family<DateTime?, String>((
  ref,
  claimId,
) async {
  ref.watch(providerAccountProvider);
  return (await ref.watch(providerApiProvider).claim(claimId)).respondBy;
});

final liveStatusOptionsProvider = FutureProvider.autoDispose<LiveStatusOptions>((ref) {
  ref.watch(providerAccountProvider);
  return ref.watch(providerApiProvider).liveStatusOptions();
});

typedef BranchesQuery = ({String businessId, String languageCode});

final branchesProvider = FutureProvider.autoDispose.family<List<BranchSummary>, BranchesQuery>((
  ref,
  query,
) {
  ref.watch(providerAccountProvider);
  return ref.watch(providerApiProvider).branches(query.businessId, query.languageCode);
});

/// The same, read again when a claim is opened. Keep it apart from [branchesProvider], which Today
/// holds: the owner publishes on the web, and the claim would say what was true before (BUG-083).
final claimedBranchesProvider = FutureProvider.autoDispose
    .family<List<BranchSummary>, BranchesQuery>((ref, query) {
      ref.watch(providerAccountProvider);
      return ref.watch(providerApiProvider).branches(query.businessId, query.languageCode);
    });

/// What customers say is wrong with a business (ST-071).
final shopReportsProvider = FutureProvider.autoDispose.family<List<ShopReport>, String>((
  ref,
  businessId,
) {
  ref.watch(providerAccountProvider);
  return ref.watch(providerApiProvider).shopReports(businessId);
});

/// SCR-MP-04's read of one branch (design §9.2 item 4).
final branchScheduleProvider = FutureProvider.autoDispose.family<BranchSchedule, String>((
  ref,
  branchId,
) {
  ref.watch(providerAccountProvider);
  return ref.watch(providerApiProvider).branchSchedule(branchId);
});

/// The business and branch Today shows. Kept in memory only (UX: "the last one used is
/// remembered in memory only"), and forgotten when the account changes.
typedef TodaySelection = ({String? businessId, String? branchId});

class TodaySelectionNotifier extends Notifier<TodaySelection> {
  @override
  TodaySelection build() {
    ref.watch(providerAccountProvider);
    return (businessId: null, branchId: null);
  }

  void chooseBusiness(String businessId) => state = (businessId: businessId, branchId: null);

  void chooseBranch(String branchId) => state = (businessId: state.businessId, branchId: branchId);

  /// AC-m1.8: the chosen branch is gone, so the first one the list gives is shown instead.
  void forgetBranch() => state = (businessId: state.businessId, branchId: null);
}

final todaySelectionProvider = NotifierProvider<TodaySelectionNotifier, TodaySelection>(
  TodaySelectionNotifier.new,
);

/// The chosen business, or the first one when none is chosen or the chosen one is gone.
MyBusiness? chosenOf(List<MyBusiness> businesses, String? chosenId) =>
    businesses.where((business) => business.id == chosenId).firstOrNull ?? businesses.firstOrNull;

/// The chosen branch, or the first one the list gives.
BranchSummary? chosenBranchOf(List<BranchSummary> branches, String? chosenId) =>
    branches.where((branch) => branch.id == chosenId).firstOrNull ?? branches.firstOrNull;
