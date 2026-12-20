import 'package:material_ui/material_ui.dart';

import '../../../core/browser.dart';
import '../../../core/provider/web_pages.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'today_rules.dart';

/// SCR-MP-01's verification card (UX M1, AC-m1.4, AC-m1.5): a state line and at most one action.
/// The claim screens are m3, so in m1 each action opens the web page that does it.
class VerificationCard extends StatelessWidget {
  const VerificationCard({super.key, required this.businessId, required this.verification});

  final String businessId;
  final Verification verification;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final (line, action) = _contentOf(strings);

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Semantics(
              header: true,
              child: Text(
                strings.mpTodayVerificationTitle,
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
            const SizedBox(height: 8),
            Text(line),
            if (action case (final label, final page)) ...[
              const SizedBox(height: 8),
              OutlinedButton(
                style: OutlinedButton.styleFrom(minimumSize: const Size(48, 48)),
                onPressed: () => openInBrowser(context, page),
                child: Text(label),
              ),
            ],
          ],
        ),
      ),
    );
  }

  (String, (String, Uri)?) _contentOf(AppLocalizations strings) => switch (verification) {
    NotSubmitted() => (
      strings.mpTodayVerificationUnverified,
      (strings.mpTodayFinishOnWeb, ProviderWebPages.business(businessId)),
    ),
    BeingChecked() => (strings.mpTodayVerificationPending, null),
    NeedsInformation(:final claimId) => (
      strings.mpTodayVerificationNeedsInfo,
      (strings.mpTodayReply, ProviderWebPages.claim(claimId)),
    ),
    NotApproved(claimId: final claimId?) => (
      strings.mpTodayVerificationRejectedShort,
      (strings.mpTodaySeeDetails, ProviderWebPages.claim(claimId)),
    ),
    // Someone else's claim was turned down: there is nothing of the caller's to open.
    NotApproved(claimId: null) => (strings.mpTodayVerificationRejectedShort, null),
    Verified() => (strings.mpTodayVerificationVerified, null),
    Revoked() => (strings.mpTodayVerificationRevoked, null),
    Suspended() => (strings.mpTodaySuspended, null),
    OtherVerification(:final status) => (status, null),
  };
}
