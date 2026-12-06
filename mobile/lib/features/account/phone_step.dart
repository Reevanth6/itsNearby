import 'package:material_ui/material_ui.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../core/api_client.dart';
import '../../l10n/generated/app_localizations.dart';
import 'mobile_number_formatter.dart';
import 'notice_text.dart';
import 'request_countdowns.dart';
import 'sign_in_flow.dart';
import 'sign_in_notice.dart';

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
    final canSend = !flow.isBusy && flow.countdowns.secondsLeft(SignInRequest.send) == 0;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(strings.signInIntro),
        const SizedBox(height: 16),
        TextField(
          controller: mobile,
          keyboardType: TextInputType.phone,
          autofillHints: const [AutofillHints.telephoneNumberNational],
          inputFormatters: const [MobileNumberFormatter()],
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
        CheckboxListTile(
          value: flow.acceptsLegal,
          onChanged: (isChecked) => flow.setAcceptsLegal(isChecked == true),
          title: Text(strings.acceptLegal),
          subtitle: legalError == null ? null : NoticeText(legalError),
          isError: legalError != null,
          controlAffinity: ListTileControlAffinity.leading,
          contentPadding: EdgeInsets.zero,
        ),
        const _LegalLinks(),
        CheckboxListTile(
          value: flow.isAdult,
          onChanged: (isChecked) => flow.setIsAdult(isChecked == true),
          title: Text(strings.ageConfirmation),
          controlAffinity: ListTileControlAffinity.leading,
          contentPadding: EdgeInsets.zero,
        ),
        const SizedBox(height: 8),
        FilledButton(
          onPressed: canSend ? () => flow.send(mobile.text, languageCode) : null,
          child: Text(strings.sendCode),
        ),
        if (flow.isUnderAgeNoticeShown) const _UnderAgeNotice(),
      ],
    );
  }
}

/// LEG-04: the current Terms and Privacy Notice, opened in the browser so the screen keeps what
/// was typed. The pages come with ST-080.
class _LegalLinks extends StatelessWidget {
  const _LegalLinks();

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Wrap(
      children: [
        TextButton(onPressed: () => _open(context, 'terms'), child: Text(strings.termsOfUse)),
        TextButton(onPressed: () => _open(context, 'privacy'), child: Text(strings.privacyNotice)),
      ],
    );
  }

  Future<void> _open(BuildContext context, String slug) async {
    final messenger = ScaffoldMessenger.of(context);
    final failure = AppLocalizations.of(context).genericError;
    final languageCode = Localizations.localeOf(context).languageCode;
    final legalPage = Uri.parse('$webBaseUrl/$languageCode/legal/$slug');
    if (!await launchUrl(legalPage, mode: LaunchMode.externalApplication)) {
      messenger.showSnackBar(SnackBar(content: Text(failure)));
    }
  }
}

/// LEG-02: no account under 18; searching and browsing stay open.
class _UnderAgeNotice extends StatelessWidget {
  const _UnderAgeNotice();

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsets.only(top: 16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          NoticeText(strings.underAgeNotice, isError: false),
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: Text(strings.continueBrowsing),
          ),
        ],
      ),
    );
  }
}
