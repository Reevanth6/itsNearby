import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/browser.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/web_pages.dart';
import '../../../core/screen_privacy.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../common/load_failed.dart';
import '../status/status_panels.dart';
import '../today/today_providers.dart';
import 'add_evidence.dart';
import 'appeal_screen.dart';
import 'claim_sections.dart';
import 'claim_text.dart';
import 'evidence_list.dart';
import 'reply_form.dart';

const _unprocessableStatus = 422;
const _invalidTransitionCode = 'invalid_state_transition';

/// Every action on the screen is full width and at least 48 dp tall (UX M1).
final _actionStyle = ButtonStyle(minimumSize: WidgetStateProperty.all(const Size.fromHeight(48)));

/// The withdrawal last sent, with the status it was sent from: a retry of the same attempt sends
/// its key again (security ST-053 S-68).
typedef _Withdrawal = ({String fromStatus, String idempotencyKey});

/// SCR-MP-03, the caller's claim (ST-054 m3a, m3b; UX SCR-MP-03; PO AC-m3.1 to AC-m3.6): who
/// claims what, where it stands and what happened, the files and their review, and the action the
/// status allows: add evidence and reply to a request, add evidence and appeal (ST-093), withdraw,
/// "Go to Today", or the web
/// for what the phone doesn't do (finishing a draft). Nothing is queued offline.
class ClaimScreen extends ConsumerStatefulWidget {
  const ClaimScreen({super.key, required this.claimId});

  final String claimId;

  @override
  ConsumerState<ClaimScreen> createState() => _ClaimScreenState();
}

class _ClaimScreenState extends ConsumerState<ClaimScreen> {
  var _isSending = false;
  var _isUploading = false;

  /// A file is being removed: the reply and a withdrawal wait for it (design §9.9).
  var _isRemoving = false;
  _Withdrawal? _lastWithdrawal;

  @override
  void initState() {
    super.initState();
    // Another account, or none: nothing read for the last one stays on screen, nor can be sent
    // for it (security S-22, S-23). Today shows the new account's.
    // Riverpod closes this listener with the state, so it never runs for a gone screen.
    ref.listenManual(
      providerAccountProvider,
      (_, _) => Navigator.of(context).popUntil((route) => route.isFirst),
    );
  }

  /// The last action's line (UX N6: in the screen, announced).
  String _result = '';

  final _scroll = ScrollController();

  /// The appeal's reason as typed, kept while the person comes back here for a file (A-UX1). In
  /// memory only: it goes with the screen, so with the account too.
  String _appealReason = '';

  @override
  void dispose() {
    _scroll.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final claim = ref.watch(claimProvider(widget.claimId));
    // The claim's documents are named and chosen here: not for a screenshot or a recording.
    return PrivateScreen(
      child: Scaffold(
        appBar: AppBar(title: Text(strings.mpClaimPageTitle)),
        body: switch (claim.value) {
          final ProviderClaim value => _view(strings, value, claim.error),
          null when claim.hasError => LoadFailed(
            problem: claim.error,
            onRetry: _reRead,
            noAccessText: strings.mpClaimNoAccess,
          ),
          null => const Center(child: CircularProgressIndicator()),
        },
      ),
    );
  }

  /// [readProblem]: the last read of the claim failed, so what is shown may be old; nothing is sent
  /// from it until a read succeeds (a file just added wouldn't be named, S-7).
  Widget _view(AppLocalizations strings, ProviderClaim claim, Object? readProblem) {
    final isStale = readProblem != null;
    final note = teamNoteOf(claim);
    // Not a lazy list: a child far out of sight would be disposed, and with it an upload on its way
    // or the end of a removal the buttons wait for (security S-8).
    return SingleChildScrollView(
      controller: _scroll,
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const OfflineBanner(),
          // First, so it is in sight at the top whatever the text size (A-UX6).
          Semantics(container: true, liveRegion: true, child: Text(_result)),
          if (isStale) LoadFailed(problem: readProblem, onRetry: _reRead),
          ClaimHeader(claim: claim),
          const SizedBox(height: 16),
          ClaimDetails(claim: claim),
          if (note != null) ...[const SizedBox(height: 16), TeamNote(note: note)],
          const SizedBox(height: 16),
          ..._actionsOf(strings, claim, isStale: isStale),
          const SizedBox(height: 16),
          EvidenceList(
            // Keyed: lines above it come and go ("Needs a connection"), and its removal must keep
            // its state (security S-24).
            key: const ValueKey('claim-evidence'),
            claim: claim,
            isBlocked: _isUploading || _isSending,
            onBusy: (isBusy) => setState(() => _isRemoving = isBusy),
            onReRead: _reReadAndWait,
          ),
          const SizedBox(height: 16),
          ClaimTimeline(history: claim.history),
        ],
      ),
    );
  }

  List<Widget> _actionsOf(AppLocalizations strings, ProviderClaim claim, {required bool isStale}) {
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    // A file on its way holds the appeal and a withdrawal: sent before it, they'd go without it.
    final isFilesBusy = _isUploading || _isRemoving;
    final canSend = !isOffline && !_isSending && !isFilesBusy && !isStale;
    final canWithdraw = withdrawableStatuses.contains(claim.status);
    final canAppeal = claim.status == 'REJECTED' && claim.isAppealable;
    return [
      switch (claim.status) {
        'DRAFT' => _WebButton(label: strings.mpTodayFinishOnWeb, page: _draftPage),
        'INFO_REQUESTED' => _InfoRequested(
          addEvidence: _addEvidence(claim),
          reply: ReplyForm(
            claim: claim,
            isFilesBusy: isFilesBusy,
            isStale: isStale,
            onSent: () => _onChanged(strings.mpClaimSent),
            onReRead: _reReadWithToday,
          ),
        ),
        'REJECTED' when canAppeal => Padding(
          padding: const EdgeInsets.only(bottom: 24),
          child: _addEvidence(claim),
        ),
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
          child: Text(strings.mpClaimWriteAppeal),
        ),
      if (canWithdraw)
        OutlinedButton(
          style: _actionStyle,
          onPressed: canSend ? () => _confirmWithdraw(claim) : null,
          child: Text(strings.mpClaimWithdraw),
        ),
      if (isOffline && (canAppeal || canWithdraw)) Text(strings.mpCommonNeedsConnection),
      if (!isOffline && isFilesBusy && canAppeal) Text(strings.mpClaimFilesBusy),
    ];
  }

  Widget _addEvidence(ProviderClaim claim) => AddEvidence(
    claim: claim,
    isRemoving: _isRemoving,
    onReRead: _reReadAndWait,
    onBusy: (isBusy) {
      if (mounted) setState(() => _isUploading = isBusy);
    },
  );

  Uri get _draftPage => ProviderWebPages.claim(widget.claimId);

  void _reRead() => ref.invalidate(claimProvider(widget.claimId));

  /// The claim and everything Today read from the claims change with it (AC-m3.4: a withdrawn
  /// last claim leaves the no-business state on the next start).
  void _onChanged(String result) {
    _say(result);
    _reReadWithToday();
  }

  /// Says [result] in the screen's line, at its top: the actions sit below the files, and a line
  /// out of sight isn't read out by TalkBack (ST-093, A-UX3).
  void _say(String result) {
    setState(() => _result = result);
    // None while the page isn't shown (its read gave no claim).
    for (final position in _scroll.positions) {
      position.jumpTo(0);
    }
  }

  /// A form below said what happened, beside its buttons: the claim and Today are read again.
  void _reReadWithToday() {
    _reRead();
    ref
      ..invalidate(myClaimsProvider)
      ..invalidate(myBusinessesProvider);
  }

  /// As [_reReadWithToday], ending once the claim's read does, whichever way it ends (a failed read
  /// shows on the screen).
  Future<void> _reReadAndWait() async {
    _reReadWithToday();
    try {
      await ref.read(claimProvider(widget.claimId).future);
    } on ApiProblem {
      return;
    }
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
    final outcome = await Navigator.of(context).push(
      MaterialPageRoute<AppealOutcome>(
        settings: const RouteSettings(name: AppScreens.appeal),
        builder: (_) => AppealScreen(
          claim: claim,
          initialReason: _appealReason,
          onReasonChanged: (reason) => _appealReason = reason,
        ),
      ),
    );
    if (!mounted) return;
    if (outcome != null) _appealReason = '';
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
        // DEC-100: one never submitted loses its files and note, which can't be undone.
        content: Text(
          claim.status == 'DRAFT' ? strings.mpClaimWithdrawDraftBody : strings.mpClaimWithdrawBody,
        ),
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
    _say(claimFailureTextOf(strings, problem));
  }
}

/// Opens SCR-MP-03 for [claimId], from Today's verification card or its attention list.
void openClaim(BuildContext context, String claimId) => Navigator.of(context).push(
  MaterialPageRoute<void>(
    settings: const RouteSettings(name: AppScreens.claim),
    builder: (_) => ClaimScreen(claimId: claimId),
  ),
);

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

/// INFO_REQUESTED's two parts: the files first, then the reply that sends them (UX SCR-MP-03 m3).
class _InfoRequested extends StatelessWidget {
  const _InfoRequested({required this.addEvidence, required this.reply});

  final Widget addEvidence;
  final Widget reply;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [addEvidence, const SizedBox(height: 24), reply],
  );
}
