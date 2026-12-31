import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_page.dart';

ResultGroup _groupOf(String kind, String? group) => searchPageOf({
  'query': <String, Object?>{},
  'location': {'radiusKm': 5},
  'results': [
    {
      'resultKind': kind,
      'group': group,
      'offerId': 'offer-1',
      'branchId': 'branch-1',
      'title': 'Tap and pipe fitting',
      'name': 'Sharma Plumbing',
      'locationType': 'STOREFRONT',
      'categories': <Object>[],
      'isVerifiedProvider': false,
      'managementStatus': 'MANAGED',
    },
  ],
  'nextCursor': null,
  'notices': <Object>[],
})!.cards.single.group;

void main() {
  test("a card comes under the heading the API names, else its kind's (DEC-114)", () {
    expect(_groupOf('EXACT_OFFER', 'RELATED'), ResultGroup.related);
    expect(_groupOf('PROVIDER', 'RELATED'), ResultGroup.related);
    // A page kept from before the headings were named, and a name this app doesn't know.
    expect(_groupOf('EXACT_OFFER', null), ResultGroup.named);
    expect(_groupOf('PROVIDER', 'NEARBY'), ResultGroup.business);
    // SRCH-05.1: a shop that may sell it is never among the confirmed.
    expect(_groupOf('POTENTIAL_SELLER', 'NAMED'), ResultGroup.maySell);
  });
}
