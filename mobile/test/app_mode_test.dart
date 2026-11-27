import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/app_mode.dart';

void main() {
  test('app starts in customer mode without provider access', () {
    final container = ProviderContainer();
    addTearDown(container.dispose);
    expect(container.read(appModeProvider), AppMode.customer);
    expect(container.read(hasProviderAccessProvider), isFalse);
  });
}
