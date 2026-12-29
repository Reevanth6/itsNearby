import 'package:material_ui/material_ui.dart';

import '../../core/notice_text.dart';
import '../../l10n/generated/app_localizations.dart';
import 'legal_links.dart';
import 'mobile_number_formatter.dart';
import 'sign_in_flow.dart';
import 'sign_in_notice.dart';
import 'under_age_notice.dart';

/// SCR-MC-18 step 1: +91 mobile, Terms and Privacy Notice, 18 or older (LEG-02, LEG-04).
class PhoneStep extends StatelessWidget {
  const PhoneStep({super.key, required this.flow, required this.mobile});

  final SignInFlow flow;

  /// The number typed. The screen keeps it, so "Change number" shows it again.
  final TextEditingController mobile;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final mobileError = flow.noticeFor(InvalidField.mobile, strings);
    final legalError = flow.noticeFor(InvalidField.legal, strings);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(strings.signInIntro),
        const SizedBox(height: 16),
        // A node of its own: without it the box takes the whole form's size, and the line above
        // it as its name (BUG-069).
        Semantics(
          container: true,
          child: TextField(
            controller: mobile,
            keyboardType: TextInputType.phone,
            autofillHints: const [AutofillHints.telephoneNumberNational],
            inputFormatters: const [MobileNumberFormatter()],
            onChanged: flow.changeMobile,
            decoration: InputDecoration(
              labelText: strings.mobileNumber,
              // Always shown: a prefix text would appear only once the field has focus.
              prefixIcon: const Padding(
                padding: EdgeInsetsDirectional.only(start: 12, end: 8),
                child: Text('+91'),
              ),
              prefixIconConstraints: const BoxConstraints(),
              error: mobileError == null ? null : NoticeText(mobileError),
              border: const OutlineInputBorder(),
            ),
          ),
        ),
        CheckboxListTile(
          value: flow.acceptsLegal,
          onChanged: (isChecked) => flow.setAcceptsLegal(isChecked == true),
          title: Text(strings.acceptLegal),
          subtitle: legalError == null ? null : NoticeText(legalError),
          isError: legalError != null,
          controlAffinity: ListTileControlAffinity.leading,
          contentPadding: EdgeInsets.zero,
        ),
        const LegalLinks(),
        CheckboxListTile(
          value: flow.isAdult,
          onChanged: (isChecked) => flow.setIsAdult(isChecked == true),
          title: Text(strings.ageConfirmation),
          controlAffinity: ListTileControlAffinity.leading,
          contentPadding: EdgeInsets.zero,
        ),
        const SizedBox(height: 8),
        FilledButton(
          onPressed: flow.canSend ? () => flow.send(mobile.text, languageCode) : null,
          child: Text(strings.sendCode),
        ),
        if (flow.isUnderAgeNoticeShown) const UnderAgeNotice(),
      ],
    );
  }
}
