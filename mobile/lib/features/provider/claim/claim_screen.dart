import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/browser.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/web_pages.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../hours/hours_sections.dart' show LoadFailed;
import '../status/status_panels.dart';
import '../today/today_providers.dart';
import 'appeal_screen.dart';
import 'claim_sections.dart';
import 'claim_text.dart';

const _unprocessableStatus = 422;
const _invalidTransitionCode = 'invalid_state_transition';

/// Every action on the screen is full width and at least 48 dp tall (UX M1).
final _actionStyle = ButtonStyle(minimumSize: WidgetStateProperty.all(const Size.fromHeight(48)));

/// The withdrawal last sent, with the status it was sent from: a retry of the same attempt sends
/// its key again (security ST-053 S-68).
typedef _Withdrawal = ({String fromStatus, String idempotencyKey});

/// SCR-MP-03, the caller's claim (ST-054 m3a; UX SCR-MP-03; PO AC-m3.1, AC-m3.3 to AC-m3.6): who
/// claims what, where it stands and what happened, the files and their review, and the action the
/// status allows: withdraw, appeal, "Go to Today", or the web for what the phone doesn't do yet
/// (finishing a draft, replying to a request: m3b). Nothing is queued offline.
class ClaimScreen extends ConsumerStatefulWidget {
  const ClaimScreen({super.key, required this.claimId});

  final String claimId;

  @override
  ConsumerState<ClaimScreen> createState() => _ClaimScreenState();
}

class _ClaimScreenState extends ConsumerState<ClaimScreen> {
  var _isSending = false;
  _Withdrawal? _lastWithdrawal;

  /// The last action's line (UX N6: in the screen, announced).
  String _result = '';

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final claim = ref.watch(claimProvider(widget.claimId));
    return Scaffold(
      appBar: AppBar(title: Text(strings.mpClaimPageTitle)),
      body: switch (claim.value) {
        final ProviderClaim claim => _view(strings, claim),
        null when claim.hasError => LoadFailed(
          problem: claim.error,
          onRetry: _reRead,
          noAccessText: strings.mpClaimNoAccess,
        ),
        null => const Center(child: CircularProgressIndicator()),
      },
    );
  }

  Widget _view(AppLocalizations strings, ProviderClaim claim) {
    final note = teamNoteOf(claim);
    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        const OfflineBanner(),
        ClaimHeader(claim: claim),
        const SizedBox(height: 16),
        ClaimDetails(claim: claim),
        Semantics(container: true, liveRegion: true, child: Text(_result)),
        if (note != null) ...[const SizedBox(height: 16), TeamNote(note: note)],
        const SizedBox(height: 16),
        ..._actionsOf(strings, claim),
        const SizedBox(height: 16),
        EvidenceList(evidence: claim.evidence),
        const SizedBox(height: 16),
        ClaimTimeline(history: claim.history),
      ],
    );
  }

  List<Widget> _actionsOf(AppLocalizations strings, ProviderClaim claim) {
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    final canSend = !isOffline && !_isSending;
    final canWithdraw = withdrawableStatuses.contains(claim.status);
    final canAppeal = claim.status == 'REJECTED' && claim.isAppealable;
    return [
      switch (claim.status) {
        'DRAFT' => _WebButton(label: strings.mpTodayFinishOnWeb, page: _claimPage),
        'INFO_REQUESTED' => _WebButton(label: strings.mpTodayReply, page: _claimPage),
        'APPROVED' => FilledButton(
          style: _actionStyle,
          onPressed: _goToToday,
          child: Text(strings.mpClaimGoToToday),
        ),
        'WITHDRAWN' || 'EXPIRED' || 'REVOKED' => _WebButton(
          label: strings.mpClaimStartAgain,
          page: ProviderWebPages.onboarding(),
        ),
        _ => const SizedBox.shrink(),
      },
      if (canAppeal)
        FilledButton(
          style: _actionStyle,
          onPressed: canSend ? () => _appeal(claim) : null,
          child: Text(strings.mpClaimAppeal),
        ),
      if (canWithdraw)
        OutlinedButton(
          style: _actionStyle,
          onPressed: canSend ? () => _confirmWithdraw(claim) : null,
          child: Text(strings.mpClaimWithdraw),
        ),
      if (isOffline && (canAppeal || canWithdraw)) Text(strings.mpCommonNeedsConnection),
    ];
  }

  Uri get _claimPage => ProviderWebPages.claim(widget.claimId);

  void _reRead() => ref.invalidate(claimProvider(widget.claimId));

  /// The claim and everything Today read from the claims change with it (AC-m3.4: a withdrawn
  /// last claim leaves the no-business state on the next start).
  void _onChanged(String result) {
    setState(() => _result = result);
    _reRead();
    ref
      ..invalidate(myClaimsProvider)
      ..invalidate(myBusinessesProvider);
  }

  /// APPROVED: the business is the caller's now; Today reads it again.
  void _goToToday() {
    ref
      ..invalidate(myClaimsProvider)
      ..invalidate(myBusinessesProvider);
    Navigator.of(context).popUntil((route) => route.isFirst);
  }

  Future<void> _appeal(ProviderClaim claim) async {
    final strings = AppLocalizations.of(context);
    setState(() => _result = '');
    final outcome = await Navigator.of(context)
        .push(MaterialPageRoute<AppealOutcome>(builder: (_) => AppealScreen(claim: claim)));
    if (!mounted) return;
    switch (outcome) {
      case AppealOutcome.sent:
        _onChanged(strings.mpClaimSent);
      case AppealOutcome.changed:
        _onChanged(strings.mpClaimChanged);
      case null:
        break;
    }
  }

  /// UX U39, security S-8: a dialog says what happens, with focus on keeping the claim.
  Future<void> _confirmWithdraw(ProviderClaim claim) async {
    final strings = AppLocalizations.of(context);
    final isConfirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: Text(strings.mpClaimWithdrawTitle(claim.businessName)),
        content: Text(strings.mpClaimWithdrawBody),
        actions: [
          TextButton(
            autofocus: true,
            onPressed: () => Navigator.pop(dialogContext, false),
            child: Text(strings.mpClaimWithdrawKeep),
          ),
          TextButton(
            onPressed: () => Navigator.pop(dialogContext, true),
            child: Text(strings.mpClaimWithdrawConfirm),
          ),
        ],
      ),
    );
    if (isConfirmed == true && mounted) await _withdraw(claim);
  }

  Future<void> _withdraw(ProviderClaim claim) async {
    final strings = AppLocalizations.of(context);
    final api = ref.read(providerApiProvider);
    final attempt = switch (_lastWithdrawal) {
      final _Withdrawal last when last.fromStatus == claim.status => last,
      _ => (fromStatus: claim.status, idempotencyKey: api.newIdempotencyKey()),
    };
    _lastWithdrawal = attempt;
    setState(() {
      _isSending = true;
      _result = '';
    });
    try {
      await api.withdrawClaim(claim.id, idempotencyKey: attempt.idempotencyKey);
      _lastWithdrawal = null;
      if (mounted) _onChanged(strings.mpClaimWithdrawn);
    } on ApiProblem catch (problem) {
      if (!problem.mayHaveHappened) _lastWithdrawal = null;
      if (mounted) _onRefused(strings, problem);
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  /// A move the claim no longer allows (someone acted first: ClaimService.MoveAsync's 422
  /// invalid_state_transition) reads it again and says so; anything else says why as it came.
  void _onRefused(AppLocalizations strings, ApiProblem problem) {
    if (problem.status == _unprocessableStatus && problem.code == _invalidTransitionCode) {
      return _onChanged(strings.mpClaimChanged);
    }
    setState(() => _result = claimFailureTextOf(strings, problem));
  }
}

/// Opens SCR-MP-03 for [claimId], from Today's verification card or its attention list.
void openClaim(BuildContext context, String claimId) =>
    Navigator.of(context)
        .push(MaterialPageRoute<void>(builder: (_) => ClaimScreen(claimId: claimId)));

/// An action the phone hands to the web dashboard; TalkBack says it opens the browser.
class _WebButton extends StatelessWidget {
  const _WebButton({required this.label, required this.page});

  final String label;
  final Uri page;

  @override
  Widget build(BuildContext context) => Semantics(
    label: AppLocalizations.of(context).mpCommonOpensInBrowser(label),
    excludeSemantics: true,
    button: true,
    child: OutlinedButton.icon(
      style: _actionStyle,
      icon: const Icon(Icons.open_in_new),
      label: Text(label),
      onPressed: () => openInBrowser(context, page),
    ),
  );
}
