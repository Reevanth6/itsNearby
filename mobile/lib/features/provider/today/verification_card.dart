import 'package:material_ui/material_ui.dart';

import '../../../core/browser.dart';
import '../../../core/provider/web_pages.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../claim/claim_screen.dart';
import 'today_rules.dart';

/// SCR-MP-01's verification card (UX M1, AC-m1.4, AC-m1.5): a state line and at most one action.
/// A claim of the caller's opens its screen (m3a, SCR-MP-03); a business not yet sent for
/// verification is finished on the web.
class VerificationCard extends StatelessWidget {
  const VerificationCard({
    super.key,
    required this.businessId,
    required this.verification,
    this.isNotFindable = false,
  });

  final String businessId;
  final Verification verification;

  /// Verified, but customers can't find it: the card says what to do, on the web (BUG-086).
  final bool isNotFindable;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final (line, actions) = _contentOf(strings);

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
            if (isNotFindable) ...[
              const SizedBox(height: 8),
              Text(strings.mpClaimApprovedUnpublished),
            ],
            for (final (label, onPressed) in actions) ...[
              const SizedBox(height: 8),
              OutlinedButton(
                style: OutlinedButton.styleFrom(minimumSize: const Size(48, 48)),
                onPressed: () => onPressed(context),
                child: Text(label),
              ),
            ],
          ],
        ),
      ),
    );
  }

  void _openOnWeb(BuildContext context) =>
      openInBrowser(context, ProviderWebPages.business(businessId));

  /// What the card says, and its buttons.
  (String, List<(String, void Function(BuildContext))>) _contentOf(AppLocalizations strings) =>
      switch (verification) {
        NotSubmitted() => (
          strings.mpTodayVerificationUnverified,
          [(strings.mpTodayFinishOnWeb, _openOnWeb)],
        ),
        BeingChecked(claimId: final claimId?, :final hasMessage) => (
          strings.mpTodayVerificationPending,
          [
            (
              hasMessage ? strings.mpClaimTeamMessage : strings.mpTodaySeeDetails,
              (context) => openClaim(context, claimId),
            ),
          ],
        ),
        BeingChecked(claimId: null) => (strings.mpTodayVerificationPending, const []),
        NeedsInformation(:final claimId) => (
          strings.mpTodayVerificationNeedsInfo,
          [(strings.mpTodayReply, (context) => openClaim(context, claimId))],
        ),
        NotApproved(claimId: final claimId?) => (
          strings.mpTodayVerificationRejectedShort,
          [(strings.mpTodaySeeDetails, (context) => openClaim(context, claimId))],
        ),
        // Someone else's claim was turned down: there is nothing of the caller's to open.
        NotApproved(claimId: null) => (strings.mpTodayVerificationRejectedShort, const []),
        Verified(:final messageClaimId) => (
          strings.mpTodayVerificationVerified,
          [
            // Right under the line it belongs to, that customers can't find the business.
            if (isNotFindable) (strings.mpCommonOpenOnWeb, _openOnWeb),
            if (messageClaimId != null)
              (strings.mpClaimTeamMessage, (context) => openClaim(context, messageClaimId)),
          ],
        ),
        Revoked() => (strings.mpTodayVerificationRevoked, const []),
        Suspended() => (strings.mpTodaySuspended, const []),
        OtherVerification(:final status) => (status, const []),
      };
}
