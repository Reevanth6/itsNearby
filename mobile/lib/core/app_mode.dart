import 'package:flutter_riverpod/flutter_riverpod.dart';

enum AppMode { customer, provider }

/// Current mode. The Provider switch is shown only when the user holds a provider role (ARC-07.7).
final appModeProvider = StateProvider<AppMode>((ref) => AppMode.customer);

/// True once /v1/me reports `hasProviderAccess`. Stays false until auth lands.
final hasProviderAccessProvider = StateProvider<bool>((ref) => false);
