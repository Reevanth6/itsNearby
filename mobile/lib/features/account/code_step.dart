import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/notice_text.dart';
import '../../core/screen_privacy.dart';
import '../../l10n/generated/app_localizations.dart';
import 'sign_in_flow.dart';
import 'sign_in_notice.dart';

/// SCR-MC-18 step 2: the 6-digit code, resend, change number. Keyed by the challenge, so a new
/// code starts with an empty field.
class CodeStep extends StatefulWidget {
  const CodeStep({super.key, required this.flow});

  final SignInFlow flow;

  @override
  State<CodeStep> createState() => _CodeStepState();
}

class _CodeStepState extends State<CodeStep> {
  static const _codeLength = 6;

  final _code = TextEditingController();

  @override
  void dispose() {
    _code.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final flow = widget.flow;
    final strings = AppLocalizations.of(context);
    final codeError = flow.noticeFor(InvalidField.code, strings);
    // The code is on screen, typed or offered above the keyboard: not for a screenshot or a
    // recording.
    return PrivateScreen(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(strings.codeSentTo(flow.challenge!.maskedPhone)),
          const SizedBox(height: 16),
          // A node of its own: without it the box takes the whole form's size, and the line above
          // it as its name (BUG-069).
          Semantics(
            container: true,
            child: TextField(
              controller: _code,
              autofocus: true,
              keyboardType: TextInputType.number,
              // Android and iOS offer a code they saw above the keyboard (SCR-MC-18 autofill).
              autofillHints: const [AutofillHints.oneTimeCode],
              inputFormatters: [
                FilteringTextInputFormatter.digitsOnly,
                LengthLimitingTextInputFormatter(_codeLength),
              ],
              onChanged: flow.changeCode,
              decoration: InputDecoration(
                labelText: strings.codeLabel,
                error: codeError == null ? null : NoticeText(codeError),
                border: const OutlineInputBorder(),
              ),
            ),
          ),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: flow.canVerify ? () => flow.verify(_code.text) : null,
            child: Text(strings.verifyAndSignIn),
          ),
          _ResendButton(flow: flow),
          TextButton(
            onPressed: flow.isBusy ? null : flow.changeNumber,
            child: Text(strings.changeNumber),
          ),
        ],
      ),
    );
  }
}

/// "Resend code" after the API's wait, counting it down; "Get a new code" once the code is spent.
class _ResendButton extends StatelessWidget {
  const _ResendButton({required this.flow});

  final SignInFlow flow;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final wait = flow.resendWaitSeconds;
    final label = flow.isSpent
        ? strings.getNewCode
        : wait > 0
        ? strings.resendCodeIn(wait)
        : strings.resendCode;
    return OutlinedButton(
      onPressed: flow.canResend ? () => flow.resend(languageCode) : null,
      child: Text(label),
    );
  }
}
