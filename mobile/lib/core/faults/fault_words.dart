// The words a fault report may hold (ST-088 design §9.2, DEC-118). The API refuses any other
// (AndroidErrorRules), and a refused report is a fault nobody hears of: fault_contract_test.dart
// compares these with the API's. A word that was once released stays in the API's list.

/// How a fault came to us.
enum FaultKind {
  /// Flutter caught it: while building, drawing, or handling a gesture.
  framework('framework'),
  uncaught('uncaught'),

  /// Our own code did, through `reportError`, or Riverpod in a provider.
  handled('handled');

  const FaultKind(this.word);

  final String word;
}

/// The names of the app's screens, which their routes carry in `RouteSettings`.
abstract final class AppScreens {
  static const home = 'home';
  static const categories = 'categories';
  static const category = 'category';
  static const search = 'search';
  static const results = 'results';
  static const location = 'location';
  static const business = 'business';
  static const offers = 'offers';
  static const offer = 'offer';
  static const report = 'report';
  static const signIn = 'sign-in';
  static const legal = 'legal';
  static const today = 'today';
  static const hours = 'hours';
  static const specialDays = 'special-days';
  static const specialDay = 'special-day';
  static const liveStatus = 'live-status';
  static const claim = 'claim';
  static const appeal = 'appeal';
  static const reply = 'reply';

  static const all = {
    home, categories, category, search, results, location, business, offers, offer, report, //
    signIn, legal, today, hours, specialDays, specialDay, liveStatus, claim, appeal, reply,
  };
}

/// For a type, a screen or a build we have no word for.
const otherName = 'other';
const unknownWord = 'unknown';

/// Our API's paths, each id as `{id}`. A path that is in none is never sent, not even in part.
const callTemplates = {
  '/v1/auth/logout',
  '/v1/auth/otp/challenges',
  '/v1/auth/otp/challenges/{id}/resend',
  '/v1/auth/otp/verify',
  '/v1/auth/token/refresh',
  '/v1/branches/{id}',
  '/v1/branches/{id}/offers',
  '/v1/categories',
  '/v1/categories/{id}',
  '/v1/category-clusters',
  '/v1/discovery/home',
  '/v1/events/contact-click',
  '/v1/geocode/approximate-area',
  '/v1/geocode/reverse',
  '/v1/legal/policies',
  '/v1/localities',
  '/v1/me/consents',
  '/v1/me/search-history',
  '/v1/me/search-history/{id}',
  '/v1/media/uploads',
  '/v1/media/{id}',
  '/v1/media/{id}/complete',
  '/v1/offers/{id}',
  '/v1/provider/branches/{id}/hours',
  '/v1/provider/branches/{id}/live-status',
  '/v1/provider/branches/{id}/schedule',
  '/v1/provider/branches/{id}/special-hours',
  '/v1/provider/branches/{id}/special-hours/{id}',
  '/v1/provider/businesses',
  '/v1/provider/businesses/{id}/branches',
  '/v1/provider/claims',
  '/v1/provider/claims/{id}',
  '/v1/provider/claims/{id}/appeals',
  '/v1/provider/claims/{id}/evidence',
  '/v1/provider/claims/{id}/evidence/{id}',
  '/v1/provider/claims/{id}/respond',
  '/v1/provider/claims/{id}/withdraw',
  '/v1/provider/live-status-options',
  '/v1/provider/reports',
  '/v1/provider/reports/{id}/response',
  '/v1/reports',
  '/v1/search',
  '/v1/search/suggestions',
};

const _idPart = '{id}';

/// The template of a call's [path], or [unknownWord]. A part counts as an id only where a template
/// has one, so an id that happens to be a word of ours is never taken for that word.
String callTemplateOf(String path) {
  final asked = path.split('?').first;
  if (callTemplates.contains(asked)) return asked;
  final parts = asked.split('/');
  return callTemplates.firstWhere(
    (template) => _isOf(template.split('/'), parts),
    orElse: () => unknownWord,
  );
}

bool _isOf(List<String> template, List<String> parts) {
  if (template.length != parts.length) return false;
  for (final (index, part) in template.indexed) {
    if (part != _idPart && part != parts[index]) return false;
  }
  return true;
}
