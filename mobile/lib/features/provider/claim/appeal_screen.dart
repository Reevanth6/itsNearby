import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../status/status_panels.dart';
import 'claim_text.dart';

// API-40.23's refusals (ClaimFollowUps.AppealAsync, ProviderErrors), matched by status and code.
const _badRequestStatus = 400;
const _conflictStatus = 409;
const _unprocessableStatus = 422;
const _validationCode = 'validation_failed';
const _claimOpenCode = 'claim_already_open';
const _tooManyOpenCode = 'conflict';
const _changedCodes = {'invalid_state_transition', 'appeal_not_allowed'};

/// How an appeal ended, for the claim screen to say.
enum AppealOutcome { sent, changed }

/// The appeal last sent, with its reason: a retry of the same reason sends its key again, and a
/// changed reason is a new attempt (security ST-053 S-68, S-73).
typedef _SentAppeal = ({String reason, String idempotencyKey});

/// SCR-MP-03's appeal (ST-054 m3a; UX SCR-MP-03 Appeal; PO AC-m3.3; PROV-03.2): a reason of 20 to
/// 2000 characters, sent once per attempt. Pops with [AppealOutcome.sent] when it went, or
/// [AppealOutcome.changed] when the claim can no longer be appealed (the window passed, it was
/// appealed elsewhere). Nothing is queued offline; the reason stays as typed on any refusal.
class AppealScreen extends ConsumerStatefulWidget {
  const AppealScreen({super.key, required this.claim});

  final ProviderClaim claim;

  @override
  ConsumerState<AppealScreen> createState() => _AppealScreenState();
}

class _AppealScreenState extends ConsumerState<AppealScreen> {
  final _reason = TextEditingController();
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
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    return Scaffold(
      appBar: AppBar(title: Text(strings.mpClaimAppeal)),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const OfflineBanner(),
          TextField(
            controller: _reason,
            minLines: 4,
            maxLines: 10,
            maxLength: appealMaxLength,
            decoration: InputDecoration(
              labelText: strings.mpClaimAppealReason,
              helperText: strings.mpClaimAppealHint,
              helperMaxLines: 3,
              errorText: _hasTried && _isShort ? strings.mpClaimAppealTooShort : null,
            ),
            buildCounter: (
              context, {
              required currentLength,
              required isFocused,
              required maxLength,
            }) => Text(strings.mpClaimCharacters(currentLength, maxLength!)),
            onChanged: (_) => setState(() => _result = ''),
          ),
          Semantics(container: true, liveRegion: true, child: Text(_result)),
          FilledButton(
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: isOffline || _isSending ? null : _send,
            child: Text(strings.mpClaimAppeal),
          ),
          if (isOffline) Text(strings.mpCommonNeedsConnection),
        ],
      ),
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
    final attempt = switch (_lastSent) {
      final _SentAppeal last when last.reason == reason => last,
      _ => (reason: reason, idempotencyKey: api.newIdempotencyKey()),
    };
    _lastSent = attempt;
    setState(() => _isSending = true);
    try {
      await api.appealClaim(widget.claim.id, reason, idempotencyKey: attempt.idempotencyKey);
      if (mounted) Navigator.pop(context, AppealOutcome.sent);
    } on ApiProblem catch (problem) {
      if (!problem.mayHaveHappened) _lastSent = null;
      if (mounted) _onRefused(problem);
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  void _onRefused(ApiProblem problem) {
    // The window passed, it was appealed elsewhere, or the claim moved on: no appeal can go now.
    if (problem.status == _unprocessableStatus && _changedCodes.contains(problem.code)) {
      return Navigator.pop(context, AppealOutcome.changed);
    }
    final strings = AppLocalizations.of(context);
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
}
