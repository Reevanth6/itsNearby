import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_reach.dart';
import '../../../core/look/labelled_field.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/utf16_length_limiting_formatter.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../common/action_foot_bar.dart';
import '../common/load_failed.dart';
import '../status/status_panels.dart';
import '../today/today_providers.dart';

/// How a reply or an appeal ended, for the claim screen to say.
enum MessageOutcome { sent, changed }

/// The page a claimant writes to the team on (SCR-MP-03; ST-097): what to write, its length, the
/// files that go with it, which are added on the claim's page under this one, and Send. Off while
/// it is on its way, offline, and while the claim's last read failed: it may not hold these files.
class ClaimMessagePage extends ConsumerWidget {
  const ClaimMessagePage({
    super.key,
    required this.claimId,
    required this.title,
    required this.label,
    required this.hint,
    required this.errorText,
    required this.filesText,
    required this.sendLabel,
    required this.maxLength,
    required this.controller,
    required this.result,
    required this.isSending,
    required this.onChanged,
    required this.onSend,
  });

  final String claimId;
  final String title;
  final String label;
  final String hint;
  final String? errorText;
  final String filesText;
  final String sendLabel;
  final int maxLength;
  final TextEditingController controller;

  /// A refusal that isn't the field's (UX N6: in the screen, announced).
  final String result;
  final bool isSending;
  final ValueChanged<String> onChanged;
  final VoidCallback onSend;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    final read = ref.watch(claimProvider(claimId));
    final isStale = read.hasError;
    return Scaffold(
      appBar: AppBar(title: Text(title)),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const OfflineBanner(),
          LabelledField(
            label: label,
            child: TextField(
              controller: controller,
              minLines: 4,
              maxLines: 10,
              maxLength: maxLength,
              // The API's unit (S-11): a longer one would be refused as if a file were gone.
              inputFormatters: [Utf16LengthLimitingTextInputFormatter(maxLength)],
              decoration: InputDecoration(helperText: hint, errorText: errorText),
              // On a line of its own below: beside the hint it leaves no room for it in large
              // text (BUG-060).
              buildCounter: (_, {required currentLength, required isFocused, required maxLength}) =>
                  null,
              onChanged: onChanged,
            ),
          ),
          Semantics(
            container: true,
            child: Text(
              strings.mpClaimCharacters(controller.text.characters.length, maxLength),
              textAlign: TextAlign.end,
            ),
          ),
          const SizedBox(height: 8),
          Text(filesText),
          Text(strings.mpClaimMessageAddFiles),
          if (isStale)
            LoadFailed(
              problem: read.error,
              onRetry: () => ref.invalidate(claimProvider(claimId)),
              noAccessText: strings.mpClaimNoAccess,
            ),
        ],
      ),
      bottomNavigationBar: ActionFootBar(
        label: sendLabel,
        result: result,
        isOffline: isOffline,
        onPressed: isOffline || isSending || isStale ? null : onSend,
      ),
    );
  }
}

/// Closes this page only: while it is already closing (Back, another account) a pop would take the
/// page under it (security S-9).
void closeMessage(BuildContext context, MessageOutcome outcome) {
  if (ModalRoute.of(context)!.isCurrent) Navigator.pop(context, outcome);
}

/// [claim] as last read: a file removed elsewhere leaves the count and the message once it is read
/// again.
ProviderClaim claimNow(AsyncValue<ProviderClaim> read, ProviderClaim claim) => read.value ?? claim;
