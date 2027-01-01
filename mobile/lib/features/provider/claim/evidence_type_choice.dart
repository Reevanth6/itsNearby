import 'package:material_ui/material_ui.dart';

import '../../../core/look/labelled_field.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'claim_text.dart';

/// What the file is, out of a list: the document types, then the photo (UX U33).
class EvidenceTypeChoice extends StatelessWidget {
  const EvidenceTypeChoice({
    super.key,
    required this.types,
    required this.chosen,
    required this.errorText,
    required this.isEnabled,
    required this.onChosen,
  });

  final List<String> types;
  final String? chosen;
  final String? errorText;
  final bool isEnabled;
  final ValueChanged<String> onChosen;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return LabelledField(
      label: strings.mpClaimFileTypeLegend,
      child: InputDecorator(
        decoration: InputDecoration(
          errorText: errorText,
          contentPadding: const EdgeInsets.symmetric(horizontal: 12),
        ),
        child: DropdownButtonHideUnderline(
          child: DropdownButton<String>(
            value: chosen,
            isExpanded: true,
            style: Theme.of(context).textTheme.bodyLarge,
            // The names are long: each is as tall as its lines, 48 dp at least.
            itemHeight: null,
            hint: Text(strings.mpClaimFileTypeChoose),
            // The list only ever chooses; none can be cleared.
            onChanged: isEnabled ? (type) => onChosen(type!) : null,
            items: [
              for (final type in types)
                DropdownMenuItem(value: type, child: Text(evidenceTypeText(strings, type))),
            ],
          ),
        ),
      ),
    );
  }
}
