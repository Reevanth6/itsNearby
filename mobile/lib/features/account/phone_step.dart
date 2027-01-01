import 'package:material_ui/material_ui.dart';

import '../../core/look/brand_colors.dart';
import '../../core/notice_text.dart';
import '../../l10n/generated/app_localizations.dart';
import 'consent_boxes.dart';
import 'field_label.dart';
import 'mobile_number_formatter.dart';
import 'sign_in_flow.dart';
import 'sign_in_notice.dart';
import 'under_age_notice.dart';

/// SCR-MC-18 step 1: +91 mobile, Terms and Privacy Notice, 18 or older (LEG-02, LEG-04).
class PhoneStep extends StatelessWidget {
  const PhoneStep({super.key, required this.flow, required this.mobile});

  final SignInFlow flow;

  /// The number typed. The sheet keeps it, so "Change number" shows it again.
  final TextEditingController mobile;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(strings.signInIntro, style: TextStyle(color: BrandColors.of(context).mutedInk)),
        const SizedBox(height: 16),
        FieldLabel(strings.mobileNumber),
        _MobileField(flow: flow, mobile: mobile),
        const SizedBox(height: 8),
        ConsentBoxes(flow: flow),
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

/// "+91" in a box of its own, then the ten digits.
class _MobileField extends StatelessWidget {
  const _MobileField({required this.flow, required this.mobile});

  final SignInFlow flow;
  final TextEditingController mobile;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final error = flow.noticeFor(InvalidField.mobile, strings);
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      spacing: 8,
      children: [
        // Drawn as a field is, so that the two are as high as each other at every size of letters.
        IntrinsicWidth(
          child: InputDecorator(
            decoration: InputDecoration(fillColor: BrandColors.of(context).sunken),
            child: const Text('+91'),
          ),
        ),
        Expanded(
          // A node of its own, so that the box is itself and not the form around it (BUG-069).
          child: Semantics(
            container: true,
            label: strings.mobileNumber,
            child: TextField(
              controller: mobile,
              keyboardType: TextInputType.phone,
              autofillHints: const [AutofillHints.telephoneNumberNational],
              inputFormatters: const [MobileNumberFormatter()],
              onChanged: flow.changeMobile,
              decoration: InputDecoration(error: error == null ? null : NoticeText(error)),
            ),
          ),
        ),
      ],
    );
  }
}
