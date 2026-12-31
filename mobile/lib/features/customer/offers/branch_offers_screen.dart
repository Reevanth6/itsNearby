import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/clock.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/notice_text.dart';
import '../../../core/offers/offers_api.dart';
import '../../../core/profile/branch_profile.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/not_available_screen.dart';
import '../profile/profile_banners.dart';
import '../profile/read_again_on_return.dart';
import '../report/report_text.dart';
import '../results/results_list.dart' show prefetchDistance;
import 'offer_row.dart';
import 'page_problem.dart';

const _notFoundStatus = 404;

/// All that a business sells, by title (ST-066 design §3 and §5), more as it is scrolled.
// The engine finds the static route builder through its class, so both are marked.
@pragma('vm:entry-point')
class BranchOffersScreen extends ConsumerStatefulWidget {
  const BranchOffersScreen({super.key, required this.branchId});

  final String branchId;

  static void open(BuildContext context, String branchId) =>
      Navigator.of(context).restorablePush(route, arguments: branchId);

  /// Restorable, as the page under it (SRCH-06.1): [arguments] is the branch id. Anything else
  /// (another app version's state) is not available, without asking the API.
  @pragma('vm:entry-point')
  static Route<void> route(BuildContext context, Object? arguments) => MaterialPageRoute(
    settings: const RouteSettings(name: AppScreens.offers),
    builder: (_) => arguments is String && arguments.isNotEmpty
        ? BranchOffersScreen(branchId: arguments)
        : const NotAvailableScreen(),
  );

  @override
  ConsumerState<BranchOffersScreen> createState() => _BranchOffersScreenState();
}

class _BranchOffersScreenState extends ConsumerState<BranchOffersScreen> with ReadAgainOnReturn {
  String get _languageCode => Localizations.localeOf(context).languageCode;

  OfferQuery get _offersQuery => (id: widget.branchId, languageCode: _languageCode);

  @override
  BranchProfileQuery get hoursQuery => (branchId: widget.branchId, languageCode: _languageCode);

  @override
  void invalidateReads() => ref
    ..invalidate(branchProfileProvider(hoursQuery))
    ..invalidate(branchOffersProvider(_offersQuery));

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: const BrandBar(),
    body: SafeArea(
      child: _body(
        ref.watch(branchProfileProvider(hoursQuery)),
        ref.watch(branchOffersProvider(_offersQuery)),
      ),
    ),
  );

  Widget _body(AsyncValue<PublicBranch> profile, AsyncValue<OffersList> offers) {
    if (profile.isLoading || offers.isLoading) return const PageSkeleton();
    final error = profile.error ?? offers.error;
    // A business that isn't public any more: trying again can't bring it back.
    if (error case ApiProblem(status: _notFoundStatus)) return const NotAvailable();
    if (error != null) {
      return PageProblem(
        error: error,
        failure: AppLocalizations.of(context).offersUnavailable,
        onRetry: readAgain,
      );
    }
    return _OffersList(
      branch: profile.requireValue,
      list: offers.requireValue,
      now: ref.watch(clockProvider)(),
      onMore: () => unawaited(ref.read(branchOffersProvider(_offersQuery).notifier).loadMore()),
    );
  }
}

class _OffersList extends StatelessWidget {
  const _OffersList({
    required this.branch,
    required this.list,
    required this.now,
    required this.onMore,
  });

  final PublicBranch branch;
  final OffersList list;
  final DateTime now;
  final VoidCallback onMore;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    // DEC-073 item 3: nothing of a business that closed for good is for sale.
    final offers = isClosedForGood(branch) ? const <PublicOffer>[] : list.offers;
    final colors = BrandColors.of(context);
    return CustomScrollView(
      slivers: [
        SliverPadding(
          padding: const EdgeInsets.all(16),
          sliver: SliverToBoxAdapter(child: _head(strings)),
        ),
        if (offers.isNotEmpty)
          SliverPadding(
            padding: const EdgeInsets.symmetric(horizontal: 16),
            // One card, whose rows are built as they come into view.
            sliver: DecoratedSliver(
              decoration: BoxDecoration(
                color: colors.card,
                borderRadius: BorderRadius.circular(16),
                border: Border.all(color: colors.hairline),
              ),
              sliver: SliverPadding(
                padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 4),
                sliver: SliverList.builder(
                  itemCount: offers.length,
                  itemBuilder: (_, index) {
                    if (index >= offers.length - prefetchDistance) _askForMore();
                    return Material(
                      type: MaterialType.transparency,
                      child: OfferRow(
                        offer: offers[index],
                        branchId: branch.id,
                        now: now,
                        hasLine: index > 0,
                      ),
                    );
                  },
                ),
              ),
            ),
          ),
        if (!isClosedForGood(branch))
          SliverPadding(
            padding: const EdgeInsets.all(16),
            sliver: SliverToBoxAdapter(child: _end(strings)),
          ),
      ],
    );
  }

  Widget _head(AppLocalizations strings) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      PageTitle(branch.isStay ? strings.offersRooms : strings.offersTitle),
      Text(shopLine(branch, strings.localeName)),
      ProfileBanners(branch: branch),
    ],
  );

  /// A row near the end was built, as a lazy list does only when it nears the screen: the moment to
  /// ask for the next page. After the frame, as a provider can't change while widgets build; never
  /// again by itself after a page that failed.
  void _askForMore() {
    if (list.nextCursor == null || list.more != MoreOffers.idle) return;
    WidgetsBinding.instance.addPostFrameCallback((_) => onMore());
  }

  /// The list's end: nothing, the next page on its way, or that it couldn't be had.
  Widget _end(AppLocalizations strings) {
    if (list.offers.isEmpty) return Text(strings.offersEmpty);
    if (list.nextCursor == null) return const SizedBox.shrink();
    if (list.more == MoreOffers.failed) {
      return Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: 8,
        children: [
          NoticeText(strings.offersMoreFailed),
          OutlinedButton(onPressed: onMore, child: Text(strings.tryAgain)),
        ],
      );
    }
    return Center(child: NoticeText(strings.profileLoading, isError: false));
  }
}
