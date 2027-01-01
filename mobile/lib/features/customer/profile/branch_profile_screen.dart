import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/clock.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/profile/branch_profile.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../offers/page_problem.dart';
import 'contact_bar.dart';
import 'not_available_screen.dart';
import 'profile_view.dart';
import 'read_again_on_return.dart';
import 'share_button.dart';

const _notFoundStatus = 404;

/// SCR-MC-07, a branch's profile (design ST-043 §3), pushed from a result card.
// The engine finds the static route builder through its class, so both are marked.
@pragma('vm:entry-point')
class BranchProfileScreen extends ConsumerStatefulWidget {
  const BranchProfileScreen({super.key, required this.branchId});

  final String branchId;

  static void open(BuildContext context, String branchId) =>
      Navigator.of(context).restorablePush(route, arguments: branchId);

  /// Restorable, as the results under it: Android brings the profile back after ending the app
  /// (SRCH-06.1). [arguments] is the branch id; anything else (another app version's state) is
  /// not available, without asking the API.
  @pragma('vm:entry-point')
  static Route<void> route(BuildContext context, Object? arguments) => MaterialPageRoute(
    settings: const RouteSettings(name: AppScreens.business),
    builder: (_) => arguments is String && arguments.isNotEmpty
        ? BranchProfileScreen(branchId: arguments)
        : const NotAvailableScreen(),
  );

  @override
  ConsumerState<BranchProfileScreen> createState() => _BranchProfileScreenState();
}

class _BranchProfileScreenState extends ConsumerState<BranchProfileScreen> with ReadAgainOnReturn {
  BranchProfileQuery get _query =>
      (branchId: widget.branchId, languageCode: Localizations.localeOf(context).languageCode);

  @override
  BranchProfileQuery get hoursQuery => _query;

  @override
  void invalidateReads() => ref.invalidate(branchProfileProvider(_query));

  @override
  Widget build(BuildContext context) {
    final profile = ref.watch(branchProfileProvider(_query));
    final isShown = !profile.isLoading && profile.hasValue && !profile.hasError;
    final share = isShown ? shareButtonOf(context, ref, profile.requireValue) : null;
    return _ProfileScaffold(
      actions: [?share],
      bottomBar: isShown
          ? contactBarOf(context, ref, profile.requireValue, isWebsiteShown: true)
          : null,
      // Also while reading again after a sign-in or sign-out: the last answer may hold the
      // previous user's contacts (security ST-043 S-1).
      child: profile.isLoading
          ? const PageSkeleton()
          : switch (profile) {
              AsyncError(error: ApiProblem(status: _notFoundStatus)) => const NotAvailable(),
              AsyncError(:final error) => PageProblem(
                error: error,
                failure: AppLocalizations.of(context).profileUnavailable,
                onRetry: readAgain,
              ),
              _ => ProfileView(branch: profile.requireValue, now: ref.read(clockProvider)()),
            },
    );
  }
}

/// The profile's frame: the bar with Back, and the body inside the safe area.
class _ProfileScaffold extends StatelessWidget {
  const _ProfileScaffold({required this.child, this.actions = const [], this.bottomBar});

  final Widget child;

  /// Share, once the profile is shown (design §5).
  final List<Widget> actions;

  /// The contact buttons, kept in view below the profile (design §4).
  final Widget? bottomBar;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: BrandBar(actions: actions),
    body: SafeArea(bottom: bottomBar == null, child: child),
    bottomNavigationBar: bottomBar,
  );
}
