import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'core/app_mode.dart';
import 'features/customer/customer_home_screen.dart';
import 'features/provider/provider_home_screen.dart';

void main() {
  runApp(const ProviderScope(child: ItsNearbyApp()));
}

class ItsNearbyApp extends ConsumerWidget {
  const ItsNearbyApp({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final mode = ref.watch(appModeProvider);
    return MaterialApp(
      title: 'itsNearby',
      theme: ThemeData(colorSchemeSeed: const Color(0xFF0B6E4F), useMaterial3: true),
      darkTheme: ThemeData(
          colorSchemeSeed: const Color(0xFF0B6E4F), brightness: Brightness.dark, useMaterial3: true),
      supportedLocales: const [Locale('en'), Locale('kn')],
      localizationsDelegates: const [
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
      ],
      // D015 / ARC-07.7: one app with Customer and Provider modes.
      home: mode == AppMode.customer ? const CustomerHomeScreen() : const ProviderHomeScreen(),
    );
  }
}
