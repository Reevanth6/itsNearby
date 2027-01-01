import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/provider/evidence_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'claim_text.dart';

/// SCR-MP-03's files: each one's type and the review's word on it, never the file or its reference
/// (UX, S-4). While the claim takes files, for a reply or an appeal (ST-093), each file added for
/// it reads "New" and has "Remove" (API-40.19b; design ST-054 §9.9), one at a time and never while
/// [isBlocked] (a file on its way, a withdrawal sent) or offline. [onBusy] tells the screen a
/// removal is on its way, so its reply never names the file. The list says "File removed" in its
/// own line, under its title (the screen's line is out of sight here), and a refusal under its
/// file; [onReRead] reads the claim again once a file went, when the claim changed, or when the
/// answer was lost, and the removal stays on its way until that read ends, so a reply never sends
/// a file already gone.
class EvidenceList extends ConsumerStatefulWidget {
  const EvidenceList({
    super.key,
    required this.claim,
    required this.isBlocked,
    required this.onBusy,
    required this.onReRead,
  });

  final ProviderClaim claim;
  final bool isBlocked;
  final ValueChanged<bool> onBusy;
  final Future<void> Function() onReRead;

  @override
  ConsumerState<EvidenceList> createState() => _EvidenceListState();
}

class _EvidenceListState extends ConsumerState<EvidenceList> {
  static const _conflictStatus = 409;
  static const _unprocessableStatus = 422;

  String? _removingId;

  /// "File removed", announced.
  String _result = '';

  /// Why the last removal didn't go, under its file (UX N6: in the screen, announced).
  ({String evidenceId, String text})? _refusal;

  /// A draft takes files too, on the web.
  bool get _mayGetFiles => widget.claim.takesFiles || widget.claim.status == 'DRAFT';

  /// "File removed" doesn't stand beside the next upload's "Added" (A-UX8).
  @override
  void didUpdateWidget(EvidenceList oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.isBlocked && !oldWidget.isBlocked) _result = '';
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    final canRemove = !isOffline && !widget.isBlocked && _removingId == null;
    final added = widget.claim.newFiles.toSet();
    final evidence = widget.claim.evidence;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(
          header: true,
          child: Text(strings.mpClaimEvidenceTitle, style: Theme.of(context).textTheme.titleSmall),
        ),
        Semantics(container: true, liveRegion: true, child: Text(_result)),
        if (evidence.isEmpty)
          Text(_mayGetFiles ? strings.mpClaimEvidenceNone : strings.mpClaimEvidenceNoneKept),
        for (final item in evidence) ...[
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.description_outlined),
            title: Text(evidenceTypeText(strings, item.evidenceType)),
            subtitle: Text(
              item.isDeleted
                  ? strings.mpClaimFileDeleted
                  : [
                      if (added.contains(item.id)) strings.mpClaimFileNew,
                      evidenceStatusText(strings, item.status),
                      if (item.hasReference) strings.mpClaimGstinAdded,
                    ].join(' · '),
            ),
            trailing: added.contains(item.id)
                ? _RemoveButton(
                    typeText: evidenceTypeText(strings, item.evidenceType),
                    onPressed: canRemove ? () => _remove(item) : null,
                  )
                : null,
          ),
          if (_refusal case (:final evidenceId, :final text) when evidenceId == item.id)
            Semantics(container: true, liveRegion: true, child: Text(text)),
        ],
      ],
    );
  }

  Future<void> _remove(ClaimEvidence item) async {
    setState(() {
      _removingId = item.id;
      _refusal = null;
      _result = '';
    });
    widget.onBusy(true);
    try {
      await ref.read(evidenceApiProvider).removeEvidence(widget.claim.id, item.id);
      if (!mounted) return;
      setState(() => _result = AppLocalizations.of(context).mpClaimRemoved);
      await widget.onReRead();
    } on ApiProblem catch (problem) {
      if (mounted) await _onRefused(item, problem);
    } finally {
      if (mounted) {
        setState(() => _removingId = null);
        widget.onBusy(false);
      }
    }
  }

  /// A 409: the team has seen it. A 422: the claim moved on. Anything else as it came. Each says
  /// why under the file; a 422 or a lost answer reads the claim again, so a file that went goes.
  Future<void> _onRefused(ClaimEvidence item, ApiProblem problem) async {
    final strings = AppLocalizations.of(context);
    final isChanged = problem.status == _unprocessableStatus;
    final text = switch (problem.status) {
      _conflictStatus => strings.mpClaimRemoveSeen,
      _unprocessableStatus => strings.mpClaimChanged,
      _ => claimFailureTextOf(strings, problem),
    };
    setState(() => _refusal = (evidenceId: item.id, text: text));
    if (isChanged || problem.mayHaveHappened) await widget.onReRead();
  }
}

/// "Remove", 48 dp, its type named for TalkBack.
class _RemoveButton extends StatelessWidget {
  const _RemoveButton({required this.typeText, required this.onPressed});

  final String typeText;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Semantics(
      label: strings.mpClaimRemoveLabel(typeText),
      excludeSemantics: true,
      button: true,
      enabled: onPressed != null,
      child: TextButton(
        style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
        onPressed: onPressed,
        child: Text(strings.mpClaimRemove),
      ),
    );
  }
}
