import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/look/state_label.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'today_providers.dart';
import 'today_rules.dart';
import 'today_screen.dart';
import 'today_text.dart';

/// Which business Today is about: its name, which opens the switcher where there are several
/// (AC-m1.3), whether it is verified, and the caller's role.
class TodayHeading extends StatelessWidget {
  const TodayHeading({super.key, required this.business, required this.businesses});

  final MyBusiness business;
  final List<MyBusiness> businesses;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final title = PageTitle(business.nameIn(Localizations.localeOf(context).languageCode));
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (businesses.length < 2)
          title
        else
          TextButton.icon(
            style: TextButton.styleFrom(padding: EdgeInsets.zero, minimumSize: const Size(48, 48)),
            onPressed: () => chooseBusiness(context, businesses),
            icon: const Icon(Icons.arrow_drop_down),
            iconAlignment: IconAlignment.end,
            label: title,
          ),
        const SizedBox(height: 6),
        Wrap(
          spacing: 10,
          runSpacing: 6,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            // Nothing beside a suspended business, whose card says what it is.
            if (business.operationalStatus != 'SUSPENDED') _verifiedLabel(strings),
            Text(
              strings.mpShellRole(roleLabel(strings, business.mainRole)),
              style: TextStyle(color: BrandColors.of(context).mutedInk),
            ),
          ],
        ),
      ],
    );
  }

  Widget _verifiedLabel(AppLocalizations strings) => isPrivateUntilVerified(business)
      ? StateLabel(strings.mpTodayNotVerified, tone: LabelTone.careful)
      : StateLabel(strings.trustVerifiedProvider, tone: LabelTone.verified, icon: Icons.check);
}

/// The branch Today is about. Only the branches API-40.6b returns (AC-m1.3); read as "Branch:
/// {name}, {locality}. Change branch." A single branch is shown without the sheet.
class BranchSwitcher extends ConsumerWidget {
  const BranchSwitcher({super.key, required this.branches, required this.branch});

  final List<BranchSummary> branches;
  final BranchSummary branch;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final name = branch.nameIn(languageCode);
    final locality = branch.localityName;
    final shown = Text(branchPlaceOf(branch, branches, languageCode));
    const pin = Icon(Icons.location_on_outlined, size: 20);
    if (branches.length < 2) {
      return Padding(
        padding: const EdgeInsets.only(top: 12),
        child: Row(
          spacing: 8,
          children: [
            pin,
            Flexible(child: shown),
          ],
        ),
      );
    }
    void choose() => _choose(context, ref, languageCode);
    return Padding(
      padding: const EdgeInsets.only(top: 12),
      child: Align(
        alignment: AlignmentDirectional.centerStart,
        // A node of its own, so the label isn't joined to the rows below it.
        child: Semantics(
          container: true,
          button: true,
          label: locality == null
              ? strings.mpShellBranchNoLocality(name)
              : strings.mpShellBranch(name, locality),
          onTap: choose,
          excludeSemantics: true,
          child: OutlinedButton(
            style: OutlinedButton.styleFrom(
              shape: const StadiumBorder(),
              minimumSize: const Size(48, 48),
            ),
            onPressed: choose,
            child: Row(
              mainAxisSize: MainAxisSize.min,
              spacing: 6,
              children: [
                pin,
                Flexible(child: shown),
                const Icon(Icons.arrow_drop_down),
              ],
            ),
          ),
        ),
      ),
    );
  }

  Future<void> _choose(BuildContext context, WidgetRef ref, String languageCode) async {
    // Taken before the sheet opens: this widget may be gone once it closes.
    final selection = ref.read(todaySelectionProvider.notifier);
    final chosenId = await showModalBottomSheet<String>(
      context: context,
      showDragHandle: true,
      builder: (sheetContext) => SafeArea(
        child: ListView(
          shrinkWrap: true,
          children: [
            for (final option in branches)
              ListTile(
                minTileHeight: 48,
                title: Text(option.nameIn(languageCode)),
                subtitle: option.localityName == null ? null : Text(option.localityName!),
                onTap: () => Navigator.pop(sheetContext, option.id),
              ),
          ],
        ),
      ),
    );
    if (chosenId != null) selection.chooseBranch(chosenId);
  }
}
