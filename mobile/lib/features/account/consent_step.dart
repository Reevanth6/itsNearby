import 'package:material_ui/material_ui.dart';

import '../../core/notice_text.dart';
import '../../l10n/generated/app_localizations.dart';
import 'legal_links.dart';
import 'sign_in_flow.dart';
import 'sign_in_notice.dart';
import 'under_age_notice.dart';

/// The consents again, for a session that came back without them (design ST-043 §2.1, ID-02.0,
/// DEC-006): the same boxes as step 1, unticked until the user ticks them (security ST-043 S-3).
class ConsentStep extends StatelessWidget {
  const ConsentStep({super.key, required this.flow});

  final SignInFlow flow;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final legalError = flow.noticeFor(InvalidField.legal, strings);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(strings.consentAgainIntro),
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
          onPressed: flow.isBusy ? null : flow.confirmConsents,
          child: Text(strings.continueAction),
        ),
        if (flow.isUnderAgeNoticeShown) const UnderAgeNotice(),
      ],
    );
  }
}
