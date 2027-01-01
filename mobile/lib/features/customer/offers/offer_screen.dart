import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/clock.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/isolated.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/offers/offers_api.dart';
import '../../../core/profile/branch_profile.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/branch_profile_screen.dart';
import '../profile/contact_bar.dart';
import '../profile/not_available_screen.dart';
import '../profile/read_again_on_return.dart';
import '../profile/share_button.dart';
import '../report/report_text.dart';
import 'offer_view.dart';
import 'page_problem.dart';

const _notFoundStatus = 404;

/// SCR-MC-08, one product or service (ST-066 design §4 and §5): the offer as any guest reads it,
/// and its business with the contacts of who asks (ADR-12).
// The engine finds the static route builder through its class, so both are marked.
@pragma('vm:entry-point')
class OfferScreen extends ConsumerStatefulWidget {
  const OfferScreen({super.key, required this.offerId, required this.branchId});

  final String offerId;

  /// Its business: an offer that has gone can still lead there.
  final String branchId;

  static void open(BuildContext context, {required String offerId, required String branchId}) =>
      Navigator.of(context)
          .restorablePush(route, arguments: {'offerId': offerId, 'branchId': branchId});

  /// Restorable, as the results under it (SRCH-06.1): [arguments] holds both ids. Anything else
  /// (another app version's state) is not available, without asking the API.
  @pragma('vm:entry-point')
  static Route<void> route(BuildContext context, Object? arguments) => MaterialPageRoute(
    settings: const RouteSettings(name: AppScreens.offer),
    builder: (_) => switch (arguments) {
      {'offerId': final String offerId, 'branchId': final String branchId}
          when offerId.isNotEmpty && branchId.isNotEmpty =>
        OfferScreen(offerId: offerId, branchId: branchId),
      _ => const NotAvailableScreen(),
    },
  );

  @override
  ConsumerState<OfferScreen> createState() => _OfferScreenState();
}

class _OfferScreenState extends ConsumerState<OfferScreen> with ReadAgainOnReturn {
  String get _languageCode => Localizations.localeOf(context).languageCode;

  OfferQuery _in(String id) => (id: id, languageCode: _languageCode);

  @override
  BranchProfileQuery get hoursQuery => (branchId: widget.branchId, languageCode: _languageCode);

  @override
  void invalidateReads() => ref
    ..invalidate(offerDetailProvider(_in(widget.offerId)))
    ..invalidate(branchProfileProvider(hoursQuery));

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    // Read together; the contacts in the business's answer are who asks's own, so nothing of it is
    // shown while it is read again after a sign-in or sign-out (security ST-043 S-1).
    final offer = ref.watch(offerDetailProvider(_in(widget.offerId)));
    final branch = ref.watch(branchProfileProvider(hoursQuery));
    if (_isGone(offer) || _isGone(branch) || _isElsewhere(offer)) {
      return Scaffold(
        appBar: const BrandBar(),
        body: SafeArea(child: _Gone(branch: branch)),
      );
    }
    final error = offer.error ?? branch.error;
    if (offer.isLoading || branch.isLoading || error != null) {
      return Scaffold(
        appBar: const BrandBar(),
        body: SafeArea(
          child: offer.isLoading || branch.isLoading
              ? const PageSkeleton()
              : PageProblem(error: error!, failure: strings.offerUnavailable, onRetry: readAgain),
        ),
      );
    }
    final (detail, seller) = (offer.requireValue, branch.requireValue);
    final category = ref.watch(offerCategoryProvider(_in(detail.categoryId)));
    final bar = contactBarOf(context, ref, seller);
    final share = shareButtonOf(
      context,
      ref,
      seller,
      item: (detail: detail, categoryName: category.value?.name),
    );
    return Scaffold(
      appBar: BrandBar(actions: [?share]),
      body: SafeArea(
        bottom: bar == null,
        child: OfferView(
          detail: detail,
          branch: seller,
          category: category,
          now: ref.watch(clockProvider)(),
        ),
      ),
      bottomNavigationBar: bar,
    );
  }

  bool _isGone(AsyncValue<Object> answer) =>
      !answer.isLoading &&
      switch (answer.error) {
        ApiProblem(:final status) => status == _notFoundStatus,
        _ => false,
      };

  /// The offer is another business's than the page was opened from: nothing here is about both.
  bool _isElsewhere(AsyncValue<OfferDetail> offer) =>
      offer.hasValue && offer.requireValue.seller.id != widget.branchId;
}

/// AC-18: an offer that has gone says so, and leads to what its business still offers when that is
/// public. The API doesn't tell one taken down from one that never was, so neither do the words.
class _Gone extends StatelessWidget {
  const _Gone({required this.branch});

  final AsyncValue<PublicBranch> branch;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final seller = branch.isLoading || branch.hasError ? null : branch.value;
    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: 16,
          children: [
            Center(child: PageTitle(strings.offerGone)),
            if (seller == null)
              FilledButton(
                onPressed: () => Navigator.of(context).maybePop(),
                child: Text(strings.profileBack),
              )
            else
              FilledButton(
                onPressed: () => BranchProfileScreen.open(context, seller.id),
                child: Text(
                  strings.offerSeeBusiness(isolated(shopLine(seller, strings.localeName))),
                  textAlign: TextAlign.center,
                ),
              ),
          ],
        ),
      ),
    );
  }
}
