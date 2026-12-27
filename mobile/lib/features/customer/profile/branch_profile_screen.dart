import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/clock.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/notice_text.dart';
import '../../../core/profile/branch_profile.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'contact_bar.dart';
import 'profile_view.dart';
import 'share_button.dart';

const _notFoundStatus = 404;

/// SCR-MC-07, a branch's profile (design ST-043 §3), pushed from a result card.
// The engine finds the static route builder through its class, so both are marked.
@pragma('vm:entry-point')
class BranchProfileScreen extends ConsumerStatefulWidget {
  const BranchProfileScreen({super.key, required this.branchId});

  final String branchId;

  /// Restorable, as the results under it: Android brings the profile back after ending the app
  /// (SRCH-06.1). [arguments] is the branch id; anything else (another app version's state) is
  /// not available, without asking the API.
  @pragma('vm:entry-point')
  static Route<void> route(BuildContext context, Object? arguments) => MaterialPageRoute(
    builder: (_) => arguments is String && arguments.isNotEmpty
        ? BranchProfileScreen(branchId: arguments)
        : const _NotAvailableScreen(),
  );

  @override
  ConsumerState<BranchProfileScreen> createState() => _BranchProfileScreenState();
}

class _BranchProfileScreenState extends ConsumerState<BranchProfileScreen> {
  late final AppLifecycleListener _lifecycle;

  @override
  void initState() {
    super.initState();
    _lifecycle = AppLifecycleListener(onResume: _readAgainIfChanged);
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  BranchProfileQuery get _query =>
      (branchId: widget.branchId, languageCode: Localizations.localeOf(context).languageCode);

  /// Open now comes from the answer, so a screen left open past its next change reads again when
  /// it comes back, once per return (the web's rule, without a timer; design §3).
  void _readAgainIfChanged() {
    final change = ref.read(branchProfileProvider(_query)).value?.hours.nextChange;
    if (change != null && !ref.read(clockProvider)().isBefore(change.at)) {
      ref.invalidate(branchProfileProvider(_query));
    }
  }

  @override
  Widget build(BuildContext context) {
    final profile = ref.watch(branchProfileProvider(_query));
    final isShown = !profile.isLoading && profile.hasValue && !profile.hasError;
    final share = isShown ? shareButtonOf(context, ref, profile.requireValue) : null;
    return _ProfileScaffold(
      actions: [?share],
      bottomBar: isShown ? contactBarOf(context, ref, profile.requireValue) : null,
      // Also while reading again after a sign-in or sign-out: the last answer may hold the
      // previous user's contacts (security ST-043 S-1).
      child: profile.isLoading
          ? const _ProfileSkeleton()
          : switch (profile) {
              AsyncError(error: ApiProblem(status: _notFoundStatus)) => const _NotAvailable(),
              AsyncError() => _Unavailable(
                onRetry: () => ref.invalidate(branchProfileProvider(_query)),
              ),
              _ => ProfileView(branch: profile.requireValue, now: ref.read(clockProvider)()),
            },
    );
  }
}

/// The profile's frame: an app bar with Back, and the body inside the safe area. Shared, so the
/// screen for a saved route that isn't a branch id looks and works the same (architect, fb9d56e).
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

class _NotAvailableScreen extends StatelessWidget {
  const _NotAvailableScreen();

  @override
  Widget build(BuildContext context) => const _ProfileScaffold(child: _NotAvailable());
}

class _NotAvailable extends StatelessWidget {
  const _NotAvailable();

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Semantics(
              header: true,
              child: Text(
                strings.profileNotAvailableTitle,
                style: Theme.of(context).textTheme.titleMedium,
                textAlign: TextAlign.center,
              ),
            ),
            const SizedBox(height: 8),
            FilledButton(
              onPressed: () => Navigator.of(context).maybePop(),
              child: Text(strings.profileBack),
            ),
          ],
        ),
      ),
    );
  }
}

class _Unavailable extends StatelessWidget {
  const _Unavailable({required this.onRetry});

  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            NoticeText(strings.profileUnavailable),
            const SizedBox(height: 8),
            FilledButton(onPressed: onRetry, child: Text(strings.tryAgain)),
          ],
        ),
      ),
    );
  }
}

/// UX-ST-01: grey blocks where the header and hours will be, read out once.
class _ProfileSkeleton extends StatelessWidget {
  const _ProfileSkeleton();

  @override
  Widget build(BuildContext context) {
    final color = Theme.of(context).colorScheme.surfaceContainerHighest;
    Widget block(double height) => Container(
      height: height,
      margin: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
      decoration: BoxDecoration(color: color, borderRadius: BorderRadius.circular(12)),
    );
    return Semantics(
      label: AppLocalizations.of(context).profileLoading,
      liveRegion: true,
      child: ExcludeSemantics(
        child: Column(children: [block(32), block(20), block(48), block(160)]),
      ),
    );
  }
}
