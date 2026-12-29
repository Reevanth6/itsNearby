import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:share_plus/share_plus.dart';

import '../../../core/error_reporting.dart';
import '../../../core/offers/public_offer.dart';
import '../../../core/profile/public_branch.dart';
import '../../../core/profile/share_text.dart';
import '../../../core/profile/shop_title.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'profile_view.dart';

/// The profile's Share, in the app bar (design ST-043 §5, DEC-044, UX review §10), or null when it
/// is hidden: no https web site set for this build, or a slug or an id not of its form.
///
/// The text is in the app's language: the business's name in it when it has one, the first
/// category, and a service area's or hybrid's first locality. The API sends no storefront locality,
/// so a storefront's text is its name and category. An [item]'s is its title, its category once
/// that is read, and its business's locality; never an address (AC-19).
Widget? shareButtonOf(
  BuildContext context,
  WidgetRef ref,
  PublicBranch branch, {
  ({OfferDetail detail, String? categoryName})? item,
}) {
  final origin = ref.read(shareOriginProvider);
  if (origin == null) return null;
  final strings = AppLocalizations.of(context);
  final languageCode = strings.localeName;
  final category = branch.categories.firstOrNull;
  final offer = item?.detail.offer;
  final text = item == null || offer == null
      ? shareTextOf(
          origin: origin,
          languageCode: languageCode,
          name: shopTitleOf(branch, languageCode).full,
          slug: branch.slug,
          id: branch.id,
          category: category == null ? null : categoryName(category, languageCode),
          locality: branch.serviceArea?.localityNames.firstOrNull,
        )
      : shareTextOf(
          origin: origin,
          languageCode: languageCode,
          name: offer.title,
          slug: branch.slug,
          id: branch.id,
          item: (slug: offer.slug, id: offer.id),
          category: item.categoryName,
          locality: item.detail.seller.localityName,
        );
  if (text == null) return null;
  return IconButton(
    icon: const Icon(Icons.share),
    tooltip: strings.profileShare,
    onPressed: () => unawaited(
      SharePlus.instance
          .share(ShareParams(text: text))
          .then<void>(
            (_) {},
            // A phone with no share target: reported by the error's type, never the text (CS-17).
            onError: (Object error, StackTrace stack) =>
                reportError(error.runtimeType, stack, 'Share failed'),
          ),
    ),
  );
}
