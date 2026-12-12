import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/results_query.dart';

void main() {
  test('a category is the same search whatever its name is in (DEC-011)', () {
    const english = SearchCategory(id: 'cat-7', name: 'Plumbing');
    const kannada = SearchCategory(id: 'cat-7', name: 'ಪ್ಲಂಬಿಂಗ್');
    const other = SearchCategory(id: 'cat-8', name: 'Plumbing');

    expect(english, kannada);
    expect(english.hashCode, kannada.hashCode);
    expect(english, isNot(other));
  });
}
