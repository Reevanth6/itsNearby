import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_client.dart';
import '../../../core/browser.dart';
import '../../../core/notice_text.dart';
import '../../../core/profile/public_branch.dart';
import '../../../core/report/report.dart';
import '../../../core/report/report_api.dart';
import '../../../core/utf16_length_limiting_formatter.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'report_text.dart';

const _bold = TextStyle(fontWeight: FontWeight.w700);

/// SCR-MC-11, the part R0 needs, for a shop (ST-071 design §1, DEC-093): choose what is wrong, add
/// words if they help, send. Two taps, so that nobody reports a shop by mistake. No sign-in.
class ReportScreen extends ConsumerStatefulWidget {
  const ReportScreen({super.key, required this.branch});

  final PublicBranch branch;

  @override
  ConsumerState<ReportScreen> createState() => _ReportScreenState();
}

enum _Problem { noChoice, tooFewWords }

class _ReportScreenState extends ConsumerState<ReportScreen> {
  final _words = TextEditingController();
  final _wordsFocus = FocusNode();
  ReportReason? _reason;
  _Problem? _problem;
  var _isSending = false;

  /// What the last send came to; the form stays for all of them but [ReportTaken].
  ReportAnswer? _answer;

  @override
  void dispose() {
    _words.dispose();
    _wordsFocus.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: switch ((_reason, _answer)) {
          (final reason?, ReportTaken(:final isShopAsked)) => _thanks(reason, isShopAsked),
          _ => _form(),
        },
      ),
    ),
  );

  List<Widget> _form() {
    final strings = AppLocalizations.of(context);
    return [
      _Title(strings.reportTitle),
      Text(shopLine(widget.branch, strings.localeName)),
      const SizedBox(height: 12),
      _choices(strings),
      if (_problem == _Problem.noChoice) NoticeText(strings.reportChoose),
      const SizedBox(height: 12),
      if (_reason case final reason?) _whoHears(strings, reason),
      const SizedBox(height: 12),
      _buttons(strings),
      if (_refusalText(strings) case final refusal?) NoticeText(refusal),
      const SizedBox(height: 12),
      Text(strings.reportGrievance),
      Align(
        alignment: AlignmentDirectional.centerStart,
        child: TextButton(
          style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
          // English only in R0 (DEC-047 Q1), as the legal pages.
          onPressed: () => openInBrowser(context, Uri.parse('$webBaseUrl/en/grievance')),
          child: Text(strings.reportGrievanceLink),
        ),
      ),
    ];
  }

  Widget _choices(AppLocalizations strings) => Card(
    margin: EdgeInsets.zero,
    child: RadioGroup<ReportReason>(
      groupValue: _reason,
      onChanged: (chosen) => setState(() {
        _reason = chosen;
        _problem = null;
      }),
      child: Column(
        children: [
          for (final choice in shopReasonsOf(widget.branch)) ...[
            RadioListTile<ReportReason>(
              value: choice,
              title: Text(
                reasonText(strings, choice, widget.branch),
                style: choice == _reason ? _bold : null,
              ),
            ),
            if (choice == _reason) _wordsOf(strings, choice),
          ],
        ],
      ),
    ),
  );

  Widget _whoHears(AppLocalizations strings, ReportReason reason) => Card(
    margin: EdgeInsets.zero,
    color: Theme.of(context).colorScheme.surfaceContainerHighest,
    child: Padding(
      padding: const EdgeInsets.all(12),
      child: Text(
        reason.isStaffOnly || !canShopAnswer(widget.branch)
            ? strings.reportPrivateStaff
            : strings.reportPrivate,
      ),
    ),
  );

  /// The words that go with a choice, under it. What was written stays when another is chosen.
  Widget _wordsOf(AppLocalizations strings, ReportReason reason) {
    final isPhone = reason == ReportReason.wrongPhone;
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
      child: TextField(
        controller: _words,
        focusNode: _wordsFocus,
        minLines: isPhone ? 1 : 3,
        maxLines: isPhone ? 1 : 6,
        inputFormatters: const [Utf16LengthLimitingTextInputFormatter(maxReportDetails)],
        decoration: InputDecoration(
          labelText: detailsLabel(strings, reason),
          helperText: isPhone ? strings.reportDetailsPhoneHint : strings.reportDetailsHint,
          helperMaxLines: 3,
          errorMaxLines: 3,
          errorText: _problem == _Problem.tooFewWords
              ? strings.reportDetailsShort(minReportDetails, maxReportDetails)
              : null,
        ),
      ),
    );
  }

  Widget _buttons(AppLocalizations strings) => Row(
    children: [
      Expanded(
        child: FilledButton(
          style: FilledButton.styleFrom(minimumSize: const Size(48, 48)),
          onPressed: _isSending ? null : () => unawaited(_send()),
          child: Text(strings.reportSend),
        ),
      ),
      const SizedBox(width: 12),
      Expanded(
        child: OutlinedButton(
          style: OutlinedButton.styleFrom(minimumSize: const Size(48, 48)),
          onPressed: () => Navigator.of(context).pop(),
          child: Text(strings.cancel),
        ),
      ),
    ],
  );

  String? _refusalText(AppLocalizations strings) => switch (_answer) {
    ReportTargetGone() => strings.reportGone,
    ReportLimited() => strings.reportLimited,
    ReportOffline() => strings.networkError,
    ReportFailed() => strings.genericError,
    ReportTaken() || null => null,
  };

  List<Widget> _thanks(ReportReason reason, bool isShopAsked) {
    final strings = AppLocalizations.of(context);
    final (:what, :next) = thanksText(strings, reason, isShopAsked: isShopAsked);
    final name = shopLine(widget.branch, strings.localeName);
    return [
      _Title(strings.reportThanks),
      const SizedBox(height: 12),
      Card(
        margin: EdgeInsets.zero,
        child: Padding(
          padding: const EdgeInsets.all(16),
          // Read out as soon as it is there: the button that was pressed is gone (WCAG 4.1.3).
          child: Semantics(
            liveRegion: true,
            container: true,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(what, style: _bold),
                const SizedBox(height: 8),
                Text(next),
              ],
            ),
          ),
        ),
      ),
      const SizedBox(height: 12),
      OutlinedButton(
        style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
        onPressed: () => Navigator.of(context).pop(),
        child: Text(strings.reportBack(name)),
      ),
    ];
  }

  Future<void> _send() async {
    final reason = _reason;
    if (reason == null) return setState(() => _problem = _Problem.noChoice);
    final words = _words.text.trim();
    if (reason.isStaffOnly && words.length < minReportDetails) {
      setState(() => _problem = _Problem.tooFewWords);
      _wordsFocus.requestFocus();
      return;
    }
    setState(() {
      _problem = null;
      _answer = null;
      _isSending = true;
    });
    final answer = await ref.read(reportApiProvider).send(widget.branch.id, reason, details: words);
    if (!mounted) return;
    setState(() {
      _answer = answer;
      _isSending = false;
    });
  }
}

class _Title extends StatelessWidget {
  const _Title(this.text);

  final String text;

  @override
  Widget build(BuildContext context) =>
      Semantics(header: true, child: Text(text, style: Theme.of(context).textTheme.headlineSmall));
}
