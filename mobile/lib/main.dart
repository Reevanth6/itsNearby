import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/foundation.dart' show kReleaseMode;
import 'package:flutter_localizations/flutter_localizations.dart' show GlobalWidgetsLocalizations;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'core/api_client.dart';
import 'core/app_mode.dart';
import 'core/provider/pick_cache.dart';
import 'core/session.dart';
import 'features/customer/customer_home_screen.dart';
import 'features/provider/status/live_status_changes.dart';
import 'features/provider/today/today_screen.dart';
import 'l10n/generated/app_localizations.dart';

/// Brand seed colour for the Material 3 colour scheme.
const brandSeedColor = Color(0xFF0B6E4F);

/// The languages people are offered: English only at launch (DEC-071, ST-096), whatever the phone's
/// language is. The Kannada strings stay in the app; adding `Locale('kn')` here brings them back.
const offeredLocales = [Locale('en')];

// Entry point only; the root it starts is tested via itsNearbyRoot() (mobile/coverage-exclusions.md).
void main() => runApp(itsNearbyRoot(isReleaseBuild: kReleaseMode)); // coverage:ignore-line

/// The widget tree the app starts with: Riverpod scope (with the app retry policy) around the app.
/// Refuses to start a release build that has no API configured.
Widget itsNearbyRoot({required bool isReleaseBuild}) {
  ensureReleaseConfiguration(isReleaseBuild: isReleaseBuild);
  return const ProviderScope(retry: appRetryPolicy, child: ItsNearbyApp());
}

class ItsNearbyApp extends ConsumerStatefulWidget {
  const ItsNearbyApp({super.key, this.locale, this.supportedLocales = offeredLocales});

  /// Forces a language (tests, later the in-app language setting). Null follows the device.
  final Locale? locale;

  /// The languages the app can show; tests of the Kannada strings pass both.
  final List<Locale> supportedLocales;

  @override
  ConsumerState<ItsNearbyApp> createState() => _ItsNearbyAppState();
}

class _ItsNearbyAppState extends ConsumerState<ItsNearbyApp> {
  @override
  void initState() {
    super.initState();
    // ID-02: a returning user is signed in again from the stored session (ST-014).
    // Failures end in the guest view (restore()).
    unawaited(ref.read(sessionProvider.notifier).restore());
    // A claim file a killed process left in the cache (ST-054 m3b, S-9). It never throws.
    unawaited(ref.read(pickCacheProvider).sweep());
  }

  @override
  Widget build(BuildContext context) {
    final mode = ref.watch(appModeProvider);
    // Built from the start in both modes, so changes queued offline go out after the session is
    // restored, also when the app opens in customer mode (design ST-054 §9.3).
    ref.listen(liveStatusChangesProvider, (_, _) {});
    return MaterialApp(
      // SRCH-06.1: the screens and the results' place come back after Android ends the app.
      restorationScopeId: 'app',
      onGenerateTitle: (context) => AppLocalizations.of(context).appName,
      theme: ThemeData(colorSchemeSeed: brandSeedColor),
      darkTheme: ThemeData(colorSchemeSeed: brandSeedColor, brightness: Brightness.dark),
      locale: widget.locale,
      supportedLocales: widget.supportedLocales,
      // Material and Cupertino delegates come from the standalone packages (Flutter 3.47+ split).
      localizationsDelegates: const [
        AppLocalizations.delegate,
        GlobalMaterialLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
      ],
      // D015 / ARC-07.7: one app with Customer and Provider modes.
      home: switch (mode) {
        AppMode.customer => const CustomerHomeScreen(),
        AppMode.provider => const TodayScreen(),
      },
    );
  }
}
