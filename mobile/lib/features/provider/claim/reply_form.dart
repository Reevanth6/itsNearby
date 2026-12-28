import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/look/hint_lines.dart';
import '../../../core/provider/evidence_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/utf16_length_limiting_formatter.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'claim_text.dart';

/// API-40.22's longest note (ClaimFollowUps.RespondAsync).
const replyMaxLength = 1000;

/// SCR-MP-03's "Send to our team" for an INFO_REQUESTED claim (ST-054 m3b; UX SCR-MP-03 m3; PO
/// AC-m3.2; design §9.8): the note the API requires (1 to 1000 characters after trimming) and the
/// files added since the request. Off while a file is on its way ([isFilesBusy]) and offline. No
/// key: the claim's move refuses a second reply (S-8). [onSent] reads the claim again and says
/// so; a claim that changed, or a lost answer, reads it again with [onReRead], the form's own line
/// beside the button saying why. After a lost answer an IN_REVIEW claim means it went.
class ReplyForm extends ConsumerStatefulWidget {
  const ReplyForm({
    super.key,
    required this.claim,
    required this.isFilesBusy,
    required this.isStale,
    required this.onSent,
    required this.onReRead,
  });

  final ProviderClaim claim;

  /// A file is being added or removed, or the claim read after it: a reply now would miss it.
  final bool isFilesBusy;

  /// The claim shown may be old: its last read failed.
  final bool isStale;
  final VoidCallback onSent;
  final VoidCallback onReRead;

  @override
  ConsumerState<ReplyForm> createState() => _ReplyFormState();
}

class _ReplyFormState extends ConsumerState<ReplyForm> {
  static const _badRequestStatus = 400;
  static const _unprocessableStatus = 422;
  static const _validationCode = 'validation_failed';

  final _note = TextEditingController();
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
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    final canSend = !isOffline && !_isSending && !widget.isFilesBusy && !widget.isStale;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        TextField(
          controller: _note,
          minLines: 3,
          maxLines: 8,
          maxLength: replyMaxLength,
          inputFormatters: const [Utf16LengthLimitingTextInputFormatter(replyMaxLength)],
          decoration: InputDecoration(
            labelText: strings.mpClaimReply,
            helperText: strings.mpClaimReplyHint,
            helperMaxLines: hintMaxLines,
            errorText: _hasTried && _isEmpty ? strings.mpClaimReplyRequired : null,
          ),
          // On a line of its own below: beside the hint it leaves no room for it in large
          // text (BUG-060).
          buildCounter: (_, {required currentLength, required isFocused, required maxLength}) =>
              null,
          onChanged: (_) => setState(() => _result = ''),
        ),
        Semantics(
          container: true,
          child: Text(
            strings.mpClaimCharacters(_note.text.characters.length, replyMaxLength),
            textAlign: TextAlign.end,
          ),
        ),
        Semantics(container: true, liveRegion: true, child: Text(_result)),
        FilledButton(
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
          onPressed: canSend ? _send : null,
          child: Text(strings.mpClaimSend),
        ),
        if (isOffline)
          Text(strings.mpCommonNeedsConnection)
        else if (widget.isFilesBusy)
          Text(strings.mpClaimFilesBusy),
      ],
    );
  }

  Future<void> _send() async {
    setState(() {
      _hasTried = true;
      _result = '';
    });
    if (_isEmpty) return;
    final files = widget.claim.newFiles;
    setState(() => _isSending = true);
    try {
      await ref.read(evidenceApiProvider).respond(widget.claim.id, _note.text.trim(), files);
      if (mounted) widget.onSent();
    } on ApiProblem catch (problem) {
      if (mounted) _onRefused(problem, hasFiles: files.isNotEmpty);
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  /// A 422 (the claim moved on, or was answered elsewhere) reads it again and says so. A reply
  /// that may have gone also reads it again, keeping the note: if it went, the form goes with the
  /// INFO_REQUESTED status.
  /// So does a reply refused with files in it: the note was checked here, so a file is gone (S-12).
  void _onRefused(ApiProblem problem, {required bool hasFiles}) {
    final strings = AppLocalizations.of(context);
    final isFileGone =
        hasFiles && problem.status == _badRequestStatus && problem.code == _validationCode;
    final isChanged = problem.status == _unprocessableStatus || isFileGone;
    setState(
      () => _result = isChanged ? strings.mpClaimChanged : claimFailureTextOf(strings, problem),
    );
    if (isChanged || problem.mayHaveHappened) widget.onReRead();
  }
}
