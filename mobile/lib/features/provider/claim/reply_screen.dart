import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/provider/evidence_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_providers.dart';
import 'claim_text.dart';
import 'message_page.dart';

/// API-40.22's longest note (ClaimFollowUps.RespondAsync).
const replyMaxLength = 1000;

/// SCR-MP-03's reply to an INFO_REQUESTED claim (ST-054 m3b; PO AC-m3.2; design §9.8; a page of its
/// own since ST-097, as the appeal has): the note the API requires (1 to 1000 characters after
/// trimming) and the files added since the request. No key: the claim's move refuses a second reply
/// (S-8). Pops with [MessageOutcome.sent] when it went, or [MessageOutcome.changed] when the claim
/// no longer asks: it moved on, or a reply whose answer was lost had gone. The note stays as typed
/// on any refusal.
class ReplyScreen extends ConsumerStatefulWidget {
  const ReplyScreen({
    super.key,
    required this.claim,
    required this.initialNote,
    required this.onNoteChanged,
  });

  final ProviderClaim claim;

  /// What was typed before going back to the claim for a file, and each change to it.
  final String initialNote;
  final ValueChanged<String> onNoteChanged;

  @override
  ConsumerState<ReplyScreen> createState() => _ReplyScreenState();
}

class _ReplyScreenState extends ConsumerState<ReplyScreen> {
  static const _badRequestStatus = 400;
  static const _unprocessableStatus = 422;
  static const _validationCode = 'validation_failed';

  late final _note = TextEditingController(text: widget.initialNote);
  var _isSending = false;
  var _hasTried = false;

  /// A refusal (UX N6: in the screen, announced).
  String _result = '';

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  bool get _isEmpty => _note.text.trim().isEmpty;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final read = ref.watch(claimProvider(widget.claim.id));
    return ClaimMessagePage(
      claimId: widget.claim.id,
      title: strings.mpClaimWriteReply,
      label: strings.mpClaimReply,
      hint: strings.mpClaimReplyHint,
      errorText: _hasTried && _isEmpty ? strings.mpClaimReplyRequired : null,
      filesText: strings.mpClaimReplyFiles(claimNow(read, widget.claim).newFiles.length),
      sendLabel: strings.mpClaimSend,
      maxLength: replyMaxLength,
      controller: _note,
      result: _result,
      isSending: _isSending,
      onChanged: (note) {
        widget.onNoteChanged(note);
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
    if (_isEmpty) return;
    final files = claimNow(ref.read(claimProvider(widget.claim.id)), widget.claim).newFiles;
    setState(() => _isSending = true);
    try {
      await ref.read(evidenceApiProvider).respond(widget.claim.id, _note.text.trim(), files);
      if (mounted) closeMessage(context, MessageOutcome.sent);
    } on ApiProblem catch (problem) {
      if (mounted) await _onRefused(problem, hasFiles: files.isNotEmpty);
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  /// A 422: the claim moved on, or was answered elsewhere. A reply refused with files in it: the
  /// note was checked here, so a file is gone (S-12), and the claim is read again. So is it after a
  /// reply that may have gone.
  Future<void> _onRefused(ApiProblem problem, {required bool hasFiles}) async {
    if (problem.status == _unprocessableStatus) {
      return closeMessage(context, MessageOutcome.changed);
    }
    final strings = AppLocalizations.of(context);
    final isFileGone =
        hasFiles && problem.status == _badRequestStatus && problem.code == _validationCode;
    setState(
      () => _result = isFileGone ? strings.mpClaimChanged : claimFailureTextOf(strings, problem),
    );
    if (isFileGone || problem.mayHaveHappened) await _readAgain();
  }

  /// A claim that no longer asks takes no reply: its own page tells where it stands.
  Future<void> _readAgain() async {
    ref.invalidate(claimProvider(widget.claim.id));
    try {
      final claim = await ref.read(claimProvider(widget.claim.id).future);
      if (mounted && claim.status != widget.claim.status) {
        closeMessage(context, MessageOutcome.changed);
      }
    } on ApiProblem {
      // The page says so, with Try again.
      if (mounted) setState(() => _result = '');
    }
  }
}
