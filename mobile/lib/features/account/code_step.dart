import 'package:material_ui/material_ui.dart';

import '../../core/look/brand_colors.dart';
import '../../core/notice_text.dart';
import '../../core/screen_privacy.dart';
import '../../l10n/generated/app_localizations.dart';
import 'code_boxes.dart';
import 'field_label.dart';
import 'sign_in_flow.dart';
import 'sign_in_notice.dart';

/// SCR-MC-18 step 2: the 6-digit code, resend, change number. Keyed by the challenge, so a new
/// code starts with empty boxes.
class CodeStep extends StatefulWidget {
  const CodeStep({super.key, required this.flow});

  final SignInFlow flow;

  @override
  State<CodeStep> createState() => _CodeStepState();
}

class _CodeStepState extends State<CodeStep> {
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
          Text(
            strings.codeSentTo(flow.challenge!.maskedPhone),
            style: TextStyle(color: BrandColors.of(context).mutedInk),
          ),
          const SizedBox(height: 16),
          FieldLabel(strings.codeLabel),
          CodeBoxes(
            code: _code,
            label: strings.codeLabel,
            onChanged: flow.changeCode,
            isError: codeError != null,
          ),
          if (codeError != null)
            Padding(padding: const EdgeInsets.only(top: 6), child: NoticeText(codeError)),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: flow.canVerify ? () => flow.verify(_code.text) : null,
            child: Text(strings.verifyAndSignIn),
          ),
          const SizedBox(height: 8),
          _OtherWays(flow: flow),
        ],
      ),
    );
  }
}

/// "Resend code" and "Change number", side by side where they fit, else one under the other.
class _OtherWays extends StatelessWidget {
  const _OtherWays({required this.flow});

  final SignInFlow flow;

  @override
  Widget build(BuildContext context) {
    return Wrap(
      alignment: WrapAlignment.spaceBetween,
      spacing: 16,
      children: [
        _ResendButton(flow: flow),
        TextButton(
          style: TextButton.styleFrom(padding: EdgeInsets.zero),
          onPressed: flow.isBusy ? null : flow.changeNumber,
          child: Text(AppLocalizations.of(context).changeNumber),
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
    final wait = flow.resendWaitSeconds;
    final label = flow.isSpent
        ? strings.getNewCode
        : wait > 0
        ? strings.resendCodeIn(wait)
        : strings.resendCode;
    return TextButton(
      // Underlined only while it is a link; the countdown is plain, in a colour that reads.
      style: flow.canResend
          ? TextButton.styleFrom(padding: EdgeInsets.zero)
          : TextButton.styleFrom(
              padding: EdgeInsets.zero,
              disabledForegroundColor: BrandColors.of(context).mutedInk,
              // Inherits as the theme's own does, so that one can turn into the other.
              textStyle: Theme.of(context).textTheme.labelLarge?.copyWith(inherit: true),
            ),
      onPressed: flow.canResend ? () => flow.resend(languageCode) : null,
      child: Text(label),
    );
  }
}
