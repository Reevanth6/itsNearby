import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_providers.dart';
import 'claim_text.dart';
import 'message_page.dart';

// API-40.23's refusals (ClaimFollowUps.AppealAsync, ProviderErrors), matched by status and code.
const _badRequestStatus = 400;
const _conflictStatus = 409;
const _unprocessableStatus = 422;
const _validationCode = 'validation_failed';
const _claimOpenCode = 'claim_already_open';
const _tooManyOpenCode = 'conflict';
const _changedCodes = {'invalid_state_transition', 'appeal_not_allowed'};

/// The appeal last sent, its reason and its files: a retry of the same two sends its key again, and
/// changing either is a new attempt (security ST-053 S-68, S-73; ST-093 design §4.7).
typedef _SentAppeal = ({String reason, String files, String idempotencyKey});

/// SCR-MP-03's appeal (ST-054 m3a; UX SCR-MP-03 Appeal; PO AC-m3.3; PROV-03.2): a reason of 20 to
/// 2000 characters, sent once per attempt with the files added since the rejection (ST-093,
/// DEC-066), which it counts; they are added on the claim screen under it. Pops with
/// [MessageOutcome.sent] when it went, or [MessageOutcome.changed] when the claim can no longer be
/// appealed (the window passed, it was appealed elsewhere). Nothing is queued offline; the reason
/// stays as typed on any refusal.
class AppealScreen extends ConsumerStatefulWidget {
  const AppealScreen({
    super.key,
    required this.claim,
    required this.initialReason,
    required this.onReasonChanged,
  });

  final ProviderClaim claim;

  /// What was typed before going back to the claim for a file, and each change to it.
  final String initialReason;
  final ValueChanged<String> onReasonChanged;

  @override
  ConsumerState<AppealScreen> createState() => _AppealScreenState();
}

class _AppealScreenState extends ConsumerState<AppealScreen> {
  late final _reason = TextEditingController(text: widget.initialReason);
  var _isSending = false;
  var _hasTried = false;
  _SentAppeal? _lastSent;

  /// A refusal that isn't the reason's length (UX N6: in the screen, announced).
  String _result = '';

  @override
  void dispose() {
    _reason.dispose();
    super.dispose();
  }

  bool get _isShort => _reason.text.trim().length < appealMinLength;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final read = ref.watch(claimProvider(widget.claim.id));
    return ClaimMessagePage(
      claimId: widget.claim.id,
      title: strings.mpClaimWriteAppeal,
      label: strings.mpClaimAppealReason,
      hint: strings.mpClaimAppealHint,
      errorText: _hasTried && _isShort ? strings.mpClaimAppealTooShort : null,
      filesText: strings.mpClaimAppealFiles(claimNow(read, widget.claim).newFiles.length),
      sendLabel: strings.mpClaimAppeal,
      maxLength: appealMaxLength,
      controller: _reason,
      result: _result,
      isSending: _isSending,
      onChanged: (reason) {
        widget.onReasonChanged(reason);
        setState(() => _result = '');
      },
      onSend: _send,
    );
  }

  Future<void> _send() async {
    setState(() {
      _hasTried = true;
      _result = '';
    });
    if (_isShort) return;
    final api = ref.read(providerApiProvider);
    final reason = _reason.text.trim();
    final evidenceIds = [
      ...claimNow(ref.read(claimProvider(widget.claim.id)), widget.claim).newFiles,
    ]..sort();
    final files = evidenceIds.join(',');
    final attempt = switch (_lastSent) {
      final _SentAppeal last when last.reason == reason && last.files == files => last,
      _ => (reason: reason, files: files, idempotencyKey: api.newIdempotencyKey()),
    };
    _lastSent = attempt;
    setState(() => _isSending = true);
    try {
      await api.appealClaim(
        widget.claim.id,
        reason,
        evidenceIds: evidenceIds,
        idempotencyKey: attempt.idempotencyKey,
      );
      if (mounted) closeMessage(context, MessageOutcome.sent);
    } on ApiProblem catch (problem) {
      if (!problem.mayHaveHappened) _lastSent = null;
      if (mounted) await _onRefused(problem, hasFiles: evidenceIds.isNotEmpty);
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  Future<void> _onRefused(ApiProblem problem, {required bool hasFiles}) async {
    // The window passed, it was appealed elsewhere, or the claim moved on: no appeal can go now.
    if (problem.status == _unprocessableStatus && _changedCodes.contains(problem.code)) {
      return closeMessage(context, MessageOutcome.changed);
    }
    final strings = AppLocalizations.of(context);
    // The reason's length was checked here, so a refused body with files names one that is gone.
    final isFileGone =
        hasFiles && problem.status == _badRequestStatus && problem.code == _validationCode;
    if (isFileGone) return _readAgain(strings);
    setState(
      () => _result = switch (problem) {
        ApiProblem(status: _badRequestStatus, code: _validationCode) =>
          strings.mpClaimAppealTooShort,
        ApiProblem(status: _conflictStatus, code: _claimOpenCode) => strings.mpClaimAlreadyOpen,
        ApiProblem(status: _conflictStatus, code: _tooManyOpenCode) => strings.mpClaimTooManyOpen,
        _ => claimFailureTextOf(strings, problem),
      },
    );
  }

  /// Reads the claim again, so the next Send names the files it holds now; the reason stays.
  Future<void> _readAgain(AppLocalizations strings) async {
    setState(() => _result = strings.mpClaimChanged);
    ref.invalidate(claimProvider(widget.claim.id));
    try {
      await ref.read(claimProvider(widget.claim.id).future);
    } on ApiProblem {
      // The screen says so, with Try again.
      if (mounted) setState(() => _result = '');
    }
  }
}
