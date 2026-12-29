import 'dart:async';
import 'dart:math';

import 'package:dio/dio.dart';
import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show ProviderListenable;
import 'package:url_launcher/url_launcher.dart';

import '../api_client.dart';
import '../random_id.dart';
import '../search/search_values.dart';
import '../session.dart';
import 'contact_links.dart';
import 'public_branch.dart';

// Call, WhatsApp, Directions and the website as they leave the app (design ST-043 §4, ADR-12,
// API-21.6, ST-121 §8).

/// What a contact button opens. [clickKind] is API-21.6's `kind`; null for the website, whose taps
/// aren't counted (ST-121 design §10).
enum ContactAction {
  call('CALL'),
  whatsApp('WHATSAPP'),
  directions('DIRECTIONS'),
  website(null);

  const ContactAction(this.clickKind);

  final String? clickKind;
}

/// `ref.read` of a widget's or a provider's ref: what these functions need of either.
typedef ProviderReader = T Function<T>(ProviderListenable<T> provider);

/// Where a tap on a result card came from (ENG-04): its group and its 1-based place in the list.
typedef ContactPlacement = ({ResultKind resultKind, int rankPosition});

/// A random id for this run of the app, kept in memory only and sent with every click (API-21.6:
/// the web's per-tab id). Not the device id, and never stored (security ST-043 S-5).
final anonSessionIdProvider = Provider<String>((ref) => randomUuid(Random.secure()));

/// Opens [uri] in the app that handles it; false when none does or the platform refused.
Future<bool> openExternally(Uri uri) async {
  try {
    return await launchUrl(uri, mode: LaunchMode.externalApplication);
  } on PlatformException {
    return false;
  }
}

/// Directions in the user's own maps app (`geo:`), else the web's maps link in the browser
/// (architect ST-043 §9).
Future<bool> openDirections(PublicPlace place) async =>
    await openExternally(geoUri(place)) || await openExternally(mapsWebUri(place));

/// Counts a signed-in user's tap (API-21.6) with the token held now: never a refresh or a retry,
/// and the tap never waits for it (security ST-043 S-5). A click that can't be sent is dropped, as
/// a lost click is accepted (design §4); nothing is reported, so an offline tap stays quiet.
void recordContactClick(
  ProviderReader read,
  String branchId,
  ContactAction action, [
  ContactPlacement? placement,
]) {
  final kind = action.clickKind;
  final token = read(sessionProvider.notifier).currentAccessToken();
  if (kind == null || token == null) return;
  unawaited(
    read(dioProvider)
        .post<void>(
          '/v1/events/contact-click',
          data: {
            'branchId': branchId,
            'kind': kind,
            'anonSessionId': read(anonSessionIdProvider),
            'resultKind': ?placement?.resultKind.apiName,
            'rankPosition': ?placement?.rankPosition,
          },
          options: Options(headers: {'Authorization': 'Bearer $token'}),
        )
        .then<void>((_) {}, onError: (Object _) {}),
  );
}

/// A signed-in user's Call on a result card, from the card's own primary phone: counted even when
/// no app takes it, as [openContact] counts it (API-21.6).
Future<bool> openCardCall(
  ProviderReader read,
  String branchId,
  String number,
  ContactPlacement placement,
) {
  final opening = openExternally(telUri(number));
  recordContactClick(read, branchId, ContactAction.call, placement);
  return opening;
}

/// What a tap leads to: the app opened, or nothing to open (no phone, no point, no website), or
/// nothing done (sign-in left, the screen gone, no app to open it).
enum ContactOutcome { opened, noPhone, noDirections, noWebsite, notOpened }

/// Opens [action] for [branch], which the API answered for a signed-in user, and counts it.
Future<ContactOutcome> openContact(
  ProviderReader read,
  PublicBranch branch,
  ContactAction action, [
  ContactPlacement? placement,
]) async {
  // A business that closed while sign-in was open offers nothing (DEC-034).
  if (branch.operationalStatus == OperationalStatus.permanentlyClosed) {
    return ContactOutcome.notOpened;
  }
  final Future<bool> opening;
  switch (action) {
    case ContactAction.call:
      final number = callNumberOf(branch);
      if (number == null) return ContactOutcome.noPhone;
      opening = openExternally(telUri(number));
    case ContactAction.whatsApp:
      final number = whatsAppNumberOf(branch);
      if (number == null) return ContactOutcome.noPhone;
      opening = openExternally(whatsAppUri(number));
    case ContactAction.directions:
      final point = directionsPointOf(branch);
      if (point == null) return ContactOutcome.noDirections;
      opening = openDirections(point);
    case ContactAction.website:
      final website = branch.website;
      if (website == null) return ContactOutcome.noWebsite;
      opening = openExternally(website);
  }
  recordContactClick(read, branch.id, action, placement);
  return await opening ? ContactOutcome.opened : ContactOutcome.notOpened;
}
