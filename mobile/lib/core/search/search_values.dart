// The named values of an API-20.1 answer (03 §4.7), as the API spells them.

/// A name the API sends for an enum value.
mixin ApiNamed {
  String get apiName;
}

/// The value of [values] the API names [apiName]; null for a name the phone doesn't know.
T? byApiName<T extends ApiNamed>(List<T> values, Object? apiName) {
  for (final value in values) {
    if (value.apiName == apiName) return value;
  }
  return null;
}

/// What a result is (01 §3.3).
enum ResultKind with ApiNamed {
  exactOffer('EXACT_OFFER'),
  provider('PROVIDER'),
  potentialSeller('POTENTIAL_SELLER');

  const ResultKind(this.apiName);

  @override
  final String apiName;
}

/// The heading a result comes under (DEC-114): the API says which, and in what order.
enum ResultGroup with ApiNamed {
  named('NAMED'),
  business('BUSINESS'),
  related('RELATED'),
  maySell('MAY_SELL');

  const ResultGroup(this.apiName);

  @override
  final String apiName;
}

/// 01 §5.4, computed by the API: the app never works freshness out itself (UX-DS-03).
enum Freshness with ApiNamed {
  fresh('FRESH'),
  aging('AGING'),
  stale('STALE');

  const Freshness(this.apiName);

  @override
  final String apiName;
}

enum StockStatus with ApiNamed {
  inStock('IN_STOCK'),
  lowStock('LOW_STOCK'),
  outOfStock('OUT_OF_STOCK'),
  onOrder('ON_ORDER'),
  unknown('UNKNOWN');

  const StockStatus(this.apiName);

  @override
  final String apiName;
}

/// 01 §5.2: a quote has no amount; every other type has one, in rupees.
enum PriceType with ApiNamed {
  fixed('FIXED'),
  startingAt('STARTING_AT'),
  hourly('HOURLY'),
  quote('QUOTE');

  const PriceType(this.apiName);

  @override
  final String apiName;
}

/// The notices the screen has words for; the API may add others, which are left out.
enum SearchNotice with ApiNamed {
  radiusExpanded('RADIUS_EXPANDED'),
  outsideCoverage('OUTSIDE_COVERAGE'),
  thirdPartyUnavailable('THIRD_PARTY_UNAVAILABLE');

  const SearchNotice(this.apiName);

  @override
  final String apiName;
}

/// SRCH-03.2: what "Did you mean" offers.
enum DidYouMeanKind with ApiNamed {
  location('LOCATION'),
  category('CATEGORY');

  const DidYouMeanKind(this.apiName);

  @override
  final String apiName;
}
