import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/utf16_length_limiting_formatter.dart';
import '../../l10n/generated/app_localizations.dart';
import 'category_list_screen.dart';

/// Search within categories (SCR-MC-12): opens the matches, within [scope] when it is set.
class CategorySearchField extends StatelessWidget {
  const CategorySearchField({super.key, this.scope, this.initialQuery});

  final String? scope;
  final String? initialQuery;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsets.all(16),
      child: TextFormField(
        initialValue: initialQuery,
        textInputAction: TextInputAction.search,
        // The API counts UTF-16 code units, not characters: a Kannada letter is often 2–4 of them.
        inputFormatters: const [Utf16LengthLimitingTextInputFormatter(maxCategoryQueryLength)],
        decoration: InputDecoration(
          prefixIcon: const Icon(Icons.search),
          labelText: strings.searchCategories,
          border: const OutlineInputBorder(),
        ),
        onFieldSubmitted: (text) {
          final query = text.trim();
          if (query.isEmpty) return;
          Navigator.of(context).push(
            MaterialPageRoute<void>(builder: (_) => CategoryListScreen.search(query, scope: scope)),
          );
        },
      ),
    );
  }
}
