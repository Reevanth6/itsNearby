import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/browser.dart';
import '../../core/legal.dart';
import '../../l10n/generated/app_localizations.dart';

/// Settings → Legal (ST-080 slice 4; LEG-01, LEG-04): the Terms and Privacy Notice in force, the
/// Grievance Officer's contact, and raising or checking a grievance. The pages open in the browser
/// for R0 (DEC-047 Q9); the links work even when the versions can't be read.
@pragma('vm:entry-point')
class LegalScreen extends ConsumerWidget {
  const LegalScreen({super.key});

  @pragma('vm:entry-point')
  static Route<void> route(BuildContext context, Object? arguments) =>
      MaterialPageRoute(builder: (_) => const LegalScreen());

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final legal = ref.watch(legalPoliciesProvider);
    final loaded = legal.value;

    return Scaffold(
      appBar: AppBar(title: Text(strings.legal)),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(legalPoliciesProvider.future),
        child: ListView(
          children: [
            _PolicyTile(
              title: strings.termsOfUse,
              policy: loaded?.terms,
              onTap: () => _openPage(context, 'legal/terms'),
            ),
            _PolicyTile(
              title: strings.privacyNotice,
              policy: loaded?.privacy,
              onTap: () => _openPage(context, 'legal/privacy'),
            ),
            if (legal.isLoading && loaded == null)
              const Padding(
                padding: EdgeInsets.all(16),
                child: Center(child: CircularProgressIndicator()),
              ),
            if (legal.hasError && loaded == null)
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 16),
                child: Row(
                  children: [
                    Expanded(child: Text(strings.legalUnavailable)),
                    TextButton(
                      onPressed: () => ref.invalidate(legalPoliciesProvider),
                      child: Text(strings.tryAgain),
                    ),
                  ],
                ),
              ),
            const Divider(),
            ListTile(
              title: Text(strings.grievanceOfficer),
              subtitle: loaded == null
                  ? null
                  : Text('${loaded.officerName}\n${loaded.officerEmail}'),
              isThreeLine: loaded != null,
              trailing: const Icon(Icons.open_in_new),
              onTap: () => _openPage(context, 'legal/grievance-officer'),
            ),
            ListTile(
              title: Text(strings.raiseGrievance),
              trailing: const Icon(Icons.open_in_new),
              onTap: () => _openPage(context, 'grievance'),
            ),
            ListTile(
              title: Text(strings.checkGrievanceTicket),
              trailing: const Icon(Icons.open_in_new),
              onTap: () => _openPage(context, 'grievance#check-title'),
            ),
          ],
        ),
      ),
    );
  }

  /// The web page in the app language; the site sends Kannada to English while Kannada is
  /// deferred.
  Future<void> _openPage(BuildContext context, String path) {
    final languageCode = Localizations.localeOf(context).languageCode;
    return openInBrowser(context, Uri.parse('$webBaseUrl/$languageCode/$path'));
  }
}

/// A policy with its version and effective date once known; the page opens in the browser.
class _PolicyTile extends StatelessWidget {
  const _PolicyTile({required this.title, required this.policy, required this.onTap});

  final String title;
  final Policy? policy;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final known = policy;
    final effectiveDate = known?.effectiveDate;
    return ListTile(
      title: Text(title),
      subtitle: known == null
          ? null
          : Text(
              effectiveDate == null
                  ? strings.policyVersion(known.version)
                  : strings.policyVersionSince(
                      known.version,
                      DateFormat.yMMMd(strings.localeName).format(effectiveDate),
                    ),
            ),
      trailing: const Icon(Icons.open_in_new),
      onTap: onTap,
    );
  }
}

/// The app-bar entry to [LegalScreen], in both modes until the Account screen exists (SCR-MC-15).
class LegalButton extends StatelessWidget {
  const LegalButton({super.key});

  @override
  Widget build(BuildContext context) => IconButton(
    icon: const Icon(Icons.policy_outlined),
    tooltip: AppLocalizations.of(context).legal,
    onPressed: () => Navigator.restorablePush(context, LegalScreen.route),
  );
}
