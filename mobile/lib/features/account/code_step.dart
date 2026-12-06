import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import 'notice_text.dart';
import 'request_countdowns.dart';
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
    final verifyWait = flow.countdowns.secondsLeft(SignInRequest.verify);
    final canVerify = !flow.isBusy && verifyWait == 0 && (flow.isVerified || !flow.isSpent);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(strings.codeSentTo(flow.challenge!.maskedPhone)),
        const SizedBox(height: 16),
        TextField(
          controller: _code,
          autofocus: true,
          keyboardType: TextInputType.number,
          // Android and iOS offer the code from the SMS above the keyboard (SCR-MC-18 autofill).
          autofillHints: const [AutofillHints.oneTimeCode],
          inputFormatters: [
            FilteringTextInputFormatter.digitsOnly,
            LengthLimitingTextInputFormatter(_codeLength),
          ],
          decoration: InputDecoration(
            labelText: strings.codeLabel,
            error: codeError == null ? null : NoticeText(codeError),
            border: const OutlineInputBorder(),
          ),
        ),
        const SizedBox(height: 16),
        FilledButton(
          onPressed: canVerify ? () => flow.verify(_code.text) : null,
          child: Text(strings.verifyAndSignIn),
        ),
        _ResendButton(flow: flow),
        TextButton(
          onPressed: flow.isBusy ? null : flow.changeNumber,
          child: Text(strings.changeNumber),
        ),
      ],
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
    final resendWait = flow.countdowns.secondsLeft(SignInRequest.resend);
    final newCodeWait = flow.countdowns.secondsLeft(SignInRequest.send);
    final wait = flow.isSpent ? newCodeWait : resendWait;
    final label = flow.isSpent
        ? strings.getNewCode
        : resendWait > 0
        ? strings.resendCodeIn(resendWait)
        : strings.resendCode;
    return OutlinedButton(
      onPressed: flow.isBusy || wait > 0 ? null : () => flow.resend(languageCode),
      child: Text(label),
    );
  }
}
