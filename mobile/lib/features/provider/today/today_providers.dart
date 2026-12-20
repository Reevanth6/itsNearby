import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api_problem.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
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

/// A quick live-status change from Today, for one branch (online only in m1; the queue is m2).
sealed class QuickStatus {
  const QuickStatus();
}

final class QuickStatusIdle extends QuickStatus {
  const QuickStatusIdle();
}

final class QuickStatusSending extends QuickStatus {
  const QuickStatusSending(this.status);

  final String status;
}

final class QuickStatusSaved extends QuickStatus {
  const QuickStatusSaved(this.saved);

  final SavedLiveStatus saved;
}

final class QuickStatusFailed extends QuickStatus {
  const QuickStatusFailed(this.problem);

  final ApiProblem problem;
}

class QuickStatusNotifier extends Notifier<QuickStatus> {
  QuickStatusNotifier(this._branchId);

  final String _branchId;

  @override
  QuickStatus build() {
    ref.watch(providerAccountProvider);
    return const QuickStatusIdle();
  }

  /// API-40.12 for [hours]. One change at a time: a tap while one is on its way is ignored, so two
  /// taps can't race (the second would win on the server and the first's answer show last).
  Future<void> set(String status, int hours) async {
    if (state is QuickStatusSending) return;
    final account = ref.read(providerAccountProvider);
    state = QuickStatusSending(status);
    try {
      final saved = await ref.read(providerApiProvider).setLiveStatus(_branchId, status, hours);
      if (!_isStillFor(account)) return;
      state = QuickStatusSaved(saved);
      // The list re-reads, so the current line and "Recently ended" show the server's state.
      ref.invalidate(branchesProvider);
    } on ApiProblem catch (problem) {
      if (_isStillFor(account)) state = QuickStatusFailed(problem);
    }
  }

  /// Whether an answer for [account]'s tap may still be shown: the control is there, and no other
  /// account signed in while it waited. A rebuild for the new account keeps this notifier mounted,
  /// so the account is compared too (security ST-054 m1 S-2).
  bool _isStillFor(String? account) => ref.mounted && ref.read(providerAccountProvider) == account;
}

final quickStatusProvider = NotifierProvider.autoDispose
    .family<QuickStatusNotifier, QuickStatus, String>(QuickStatusNotifier.new);
