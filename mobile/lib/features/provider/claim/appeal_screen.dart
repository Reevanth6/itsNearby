import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/look/hint_lines.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/utf16_length_limiting_formatter.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../common/load_failed.dart';
import '../status/status_panels.dart';
import '../today/today_providers.dart';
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

/// The appeal last sent, its reason and its files: a retry of the same two sends its key again, and
/// changing either is a new attempt (security ST-053 S-68, S-73; ST-093 design §4.7).
typedef _SentAppeal = ({String reason, String files, String idempotencyKey});

/// SCR-MP-03's appeal (ST-054 m3a; UX SCR-MP-03 Appeal; PO AC-m3.3; PROV-03.2): a reason of 20 to
/// 2000 characters, sent once per attempt with the files added since the rejection (ST-093,
/// DEC-066), which it counts; they are added on the claim screen under it. Pops with
/// [AppealOutcome.sent] when it went, or [AppealOutcome.changed] when the claim can no longer be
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

  /// The claim as last read: a file removed elsewhere leaves the count and the appeal once it is
  /// read again.
  ProviderClaim _claimNow(AsyncValue<ProviderClaim> read) => read.value ?? widget.claim;

  bool get _isShort => _reason.text.trim().length < appealMinLength;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    final read = ref.watch(claimProvider(widget.claim.id));
    final files = _claimNow(read).newFiles;
    // The claim may not hold these files: nothing goes until a read succeeds, as on its screen.
    final isStale = read.hasError;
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
            // The API's unit (S-11): a longer reason would be refused as if a file were gone.
            inputFormatters: const [Utf16LengthLimitingTextInputFormatter(appealMaxLength)],
            decoration: InputDecoration(
              labelText: strings.mpClaimAppealReason,
              helperText: strings.mpClaimAppealHint,
              helperMaxLines: hintMaxLines,
              errorText: _hasTried && _isShort ? strings.mpClaimAppealTooShort : null,
            ),
            // On a line of its own below: beside the hint it leaves no room for it in large
            // text (BUG-060).
            buildCounter: (_, {required currentLength, required isFocused, required maxLength}) =>
                null,
            onChanged: (reason) {
              widget.onReasonChanged(reason);
              setState(() => _result = '');
            },
          ),
          Semantics(
            container: true,
            child: Text(
              strings.mpClaimCharacters(_reason.text.characters.length, appealMaxLength),
              textAlign: TextAlign.end,
            ),
          ),
          const SizedBox(height: 8),
          Text(strings.mpClaimAppealFiles(files.length)),
          Text(strings.mpClaimAppealAddFiles),
          Semantics(container: true, liveRegion: true, child: Text(_result)),
          if (isStale)
            LoadFailed(
              problem: read.error,
              onRetry: () => ref.invalidate(claimProvider(widget.claim.id)),
              noAccessText: strings.mpClaimNoAccess,
            ),
          const SizedBox(height: 16),
          FilledButton(
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: isOffline || _isSending || isStale ? null : _send,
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
    final evidenceIds = [..._claimNow(ref.read(claimProvider(widget.claim.id))).newFiles]..sort();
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
      if (mounted) _close(AppealOutcome.sent);
    } on ApiProblem catch (problem) {
      if (!problem.mayHaveHappened) _lastSent = null;
      if (mounted) await _onRefused(problem, hasFiles: evidenceIds.isNotEmpty);
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  /// Closes this screen only: while it is already closing (Back, another account) a pop would take
  /// the screen under it (security S-9).
  void _close(AppealOutcome outcome) {
    if (ModalRoute.of(context)!.isCurrent) Navigator.pop(context, outcome);
  }

  Future<void> _onRefused(ApiProblem problem, {required bool hasFiles}) async {
    // The window passed, it was appealed elsewhere, or the claim moved on: no appeal can go now.
    if (problem.status == _unprocessableStatus && _changedCodes.contains(problem.code)) {
      return _close(AppealOutcome.changed);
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
