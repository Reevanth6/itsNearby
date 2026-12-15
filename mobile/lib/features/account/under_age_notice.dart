import 'package:material_ui/material_ui.dart';

import '../../core/notice_text.dart';
import '../../l10n/generated/app_localizations.dart';

/// LEG-02: no account under 18; searching and browsing stay open.
class UnderAgeNotice extends StatelessWidget {
  const UnderAgeNotice({super.key});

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
