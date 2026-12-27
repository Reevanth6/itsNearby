import 'dart:math' as math;

import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';

// What a result card says, as text (01 §3.3, 02 §1.1), as the web's result-text.ts: each part
// once, for the card and for its accessible name.

const _metresPerKm = 1000;
const _minApproximateKm = 0.1;

/// UX-DS-16: "850 m" under a kilometre (to 10 m), else "1.2 km".
String distanceText(AppLocalizations strings, num distanceKm) {
  final metres = (distanceKm * 100).round() * 10;
  if (metres < _metresPerKm) return strings.resultsMetres(metres);
  return strings.resultsKm(_oneDecimal(distanceKm));
}

/// What a card shows of where a provider is, and what TalkBack says of it.
typedef PlaceText = ({String shown, String spoken});

/// ST-051 UX §12/§19: "~2.4 km" to a point found from an address, always in kilometres to one
/// decimal and never under 0.1, since the point may be a locality's centre. TalkBack would read
/// "~" as "tilde", so it says "About 2.4 km".
PlaceText approximateDistanceText(AppLocalizations strings, num distanceKm) {
  final km = _oneDecimal(math.max(_minApproximateKm, distanceKm));
  return (shown: strings.resultsKmApprox(km), spoken: strings.resultsKmApproxSpoken(km));
}

/// A distance, or "Serves your area" (LOC-05.1); null when neither is known. A PG that shows no
/// address doesn't serve an area, people live there: it says to call for it (ST-114, DEC-091).
PlaceText? placeText(AppLocalizations strings, ResultCard card) {
  final distanceKm = card.distanceKm;
  if (distanceKm != null) {
    if (card.isLocationApproximate) return approximateDistanceText(strings, distanceKm);
    return _sayAsShown(distanceText(strings, distanceKm));
  }
  if (!card.coversYourArea) return null;
  if (!card.isStay) return _sayAsShown(strings.cardServesYourArea);
  // Nobody is asked to call where there is no number (BUG-035).
  return card.hasPhone ? _sayAsShown(strings.stayCallForAddress) : null;
}

PlaceText _sayAsShown(String text) => (shown: text, spoken: text);

/// 02 §1.1's labels, as text: colour is never the only sign (UX-DS-01). Nothing here depends on
/// a plan or payment (SRCH-04.1).
List<String> trustLabels(AppLocalizations strings, ResultCard card) {
  final isFresh =
      card.price?.freshness == Freshness.fresh || card.stock?.freshness == Freshness.fresh;
  return [
    if (card.kind == ResultKind.potentialSeller) strings.trustMaySell,
    // About stock and price; a rental says itself whether it can be had (DEC-088).
    if (card.kind == ResultKind.exactOffer && isFresh && card.rental == null)
      strings.trustProviderConfirmed,
    if (card.isVerifiedProvider) strings.trustVerifiedProvider,
    if (!card.isManaged) strings.trustUnmanaged,
  ];
}

/// "1.2", or "3" for a whole number, as the web shows a kilometre figure.
String _oneDecimal(num value) {
  final rounded = (value * 10).round() / 10;
  return rounded == rounded.roundToDouble() ? '${rounded.round()}' : '$rounded';
}
