import 'package:flutter_test/flutter_test.dart';

import '../../support/branch_profile.dart';
import '../../support/offers_app.dart';

// Where a PG that keeps its address is said to be on its page (ST-114, DEC-091), and whom to call
// for it: nobody is asked to call where there is no number (BUG-035).

void main() {
  for (final (localities, hasPhone, words) in [
    (['Koramangala'], true, 'In Koramangala. Call for the address.'),
    (['Koramangala'], false, 'Koramangala'),
    (<String>[], true, 'Call for the address'),
    (<String>[], false, null),
  ]) {
    testWidgets('a PG that keeps its address, ${localities.length} area, '
        '${hasPhone ? 'a' : 'no'} phone: ${words ?? 'nothing'} (ST-114, BUG-035)', (tester) async {
      final app = await OffersApp.start(
        tester,
        answers: {
          OffersApp.branchPath: (_) => branchAnswer(
            changes: {
              ...serviceAreaChanges,
              'isStay': true,
              'hasPhone': hasPhone,
              'serviceArea': {'summary': '', 'localityNames': localities, 'approxRadiusKm': null},
            },
          ),
        },
      );
      await app.openShop();

      if (words != null) expect(find.text(words), findsOneWidget);
      expect(find.textContaining('Call for the address'), hasPhone ? findsOneWidget : findsNothing);
      expect(find.text('Sign in to call'), hasPhone ? findsOneWidget : findsNothing);
    });
  }
}
