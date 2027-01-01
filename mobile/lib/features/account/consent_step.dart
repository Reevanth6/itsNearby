import 'package:material_ui/material_ui.dart';

import '../../core/look/brand_colors.dart';
import '../../l10n/generated/app_localizations.dart';
import 'consent_boxes.dart';
import 'sign_in_flow.dart';
import 'under_age_notice.dart';

/// The consents again, for a session that came back without them (design ST-043 §2.1, ID-02.0,
/// DEC-006): the same boxes as step 1, unticked until the user ticks them (security ST-043 S-3).
class ConsentStep extends StatelessWidget {
  const ConsentStep({super.key, required this.flow});

  final SignInFlow flow;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(strings.consentAgainIntro, style: TextStyle(color: BrandColors.of(context).mutedInk)),
        const SizedBox(height: 8),
        ConsentBoxes(flow: flow),
        const SizedBox(height: 8),
        FilledButton(
          onPressed: flow.isBusy ? null : flow.confirmConsents,
          child: Text(strings.continueAction),
        ),
        if (flow.isUnderAgeNoticeShown) const UnderAgeNotice(),
      ],
    );
  }
}
