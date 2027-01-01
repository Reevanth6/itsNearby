import 'package:flutter/gestures.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/notice_text.dart';
import '../../core/profile/contact_actions.dart';
import '../../l10n/generated/app_localizations.dart';
import 'sign_in_flow.dart';
import 'sign_in_notice.dart';

/// The Terms with the Privacy Notice (LEG-04), and 18 or older (LEG-02): nothing is ticked for the
/// user (security ST-043 S-3).
class ConsentBoxes extends StatelessWidget {
  const ConsentBoxes({super.key, required this.flow});

  final SignInFlow flow;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final legalError = flow.noticeFor(InvalidField.legal, strings);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _ConsentRow(
          isTicked: flow.acceptsLegal,
          onTicked: flow.setAcceptsLegal,
          name: strings.acceptLegal(strings.termsOfUse, strings.privacyNotice),
          isError: legalError != null,
          words: const _LegalSentence(),
        ),
        if (legalError != null) NoticeText(legalError),
        _ConsentRow(
          isTicked: flow.isAdult,
          onTicked: flow.setIsAdult,
          name: strings.ageConfirmation,
          words: ExcludeSemantics(child: Text(strings.ageConfirmation)),
        ),
      ],
    );
  }
}

/// A box, and its words beside it, which tick it too. A screen reader hears the box say [name].
class _ConsentRow extends StatelessWidget {
  const _ConsentRow({
    required this.isTicked,
    required this.onTicked,
    required this.name,
    required this.words,
    this.isError = false,
  });

  final bool isTicked;
  final ValueChanged<bool> onTicked;
  final String name;
  final Widget words;
  final bool isError;

  @override
  Widget build(BuildContext context) => Row(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      Checkbox(
        value: isTicked,
        onChanged: (_) => onTicked(!isTicked),
        semanticLabel: name,
        isError: isError,
        materialTapTargetSize: MaterialTapTargetSize.padded,
      ),
      Expanded(
        child: GestureDetector(
          behavior: HitTestBehavior.opaque,
          excludeFromSemantics: true,
          onTap: () => onTicked(!isTicked),
          child: Padding(padding: const EdgeInsets.symmetric(vertical: 12), child: words),
        ),
      ),
    ],
  );
}

/// "I accept the Terms of Use and the Privacy Notice", with the two names as links: they open the
/// pages in force in the browser, so the sheet keeps what was typed.
class _LegalSentence extends StatefulWidget {
  const _LegalSentence();

  @override
  State<_LegalSentence> createState() => _LegalSentenceState();
}

class _LegalSentenceState extends State<_LegalSentence> {
  late final _terms = TapGestureRecognizer()..onTap = () => _open('terms');
  late final _privacy = TapGestureRecognizer()..onTap = () => _open('privacy');
  var _isOpenFailed = false;

  @override
  void dispose() {
    _terms.dispose();
    _privacy.dispose();
    super.dispose();
  }

  /// A failure is said here: a snack bar would stand behind the sheet.
  Future<void> _open(String slug) async {
    final languageCode = Localizations.localeOf(context).languageCode;
    final page = Uri.parse('$webBaseUrl/$languageCode/legal/$slug');
    final isOpened = await openExternally(page);
    if (mounted) setState(() => _isOpenFailed = !isOpened);
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text.rich(TextSpan(children: _spans(strings))),
        if (_isOpenFailed) NoticeText(strings.genericError),
      ],
    );
  }

  /// The sentence of the language, cut at the two names, which may stand in either order.
  List<TextSpan> _spans(AppLocalizations strings) {
    final recognizers = {strings.termsOfUse: _terms, strings.privacyNotice: _privacy};
    final sentence = strings.acceptLegal(strings.termsOfUse, strings.privacyNotice);
    final names = RegExp(recognizers.keys.map(RegExp.escape).join('|'));
    final spans = <TextSpan>[];
    var end = 0;
    for (final name in names.allMatches(sentence)) {
      spans
        ..add(TextSpan(text: sentence.substring(end, name.start)))
        ..add(
          TextSpan(
            text: name[0],
            style: const TextStyle(decoration: TextDecoration.underline),
            recognizer: recognizers[name[0]],
          ),
        );
      end = name.end;
    }
    return spans..add(TextSpan(text: sentence.substring(end)));
  }
}
