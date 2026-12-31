import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_client.dart';
import '../error_reporting.dart' show ourLibrary;
import 'app_exits.dart';
import 'fault_reporter.dart';
import 'fault_words.dart';

/// Starts reporting, when the build asks for it (`FAULT_REPORTS`, `APP_RELEASE`): Android only, and
/// to an https API in a release build. It is asked before [ensureReleaseConfiguration], so that
/// what goes wrong from there on is heard. Null when this build doesn't report.
FaultReporter? startFaultReporting({
  required bool isReleaseBuild,
  String asked = faultReports,
  String release = appRelease,
  String apiUrl = apiBaseUrl,
  FaultSender? sender,
  DateTime Function() now = DateTime.now,
}) {
  final isSecure = !isReleaseBuild || Uri.tryParse(apiUrl)?.scheme == 'https';
  final isOn = asked == faultReportsOn && releaseShape.hasMatch(release) && isSecure;
  if (!isOn || defaultTargetPlatform != TargetPlatform.android) return null;

  final binding = WidgetsFlutterBinding.ensureInitialized();
  final exits = AppExits(now: now);
  // At once: a crash before it has no build to its name.
  final androidVersion = exits.mark(release);
  final reporter = FaultReporter(
    release: release,
    androidVersion: androidVersion,
    sender: sender ?? FaultSender(apiUrl),
    now: now,
  );
  _listen(reporter);
  // After the first frame, so the start isn't slower for it.
  binding.addPostFrameCallback((_) => unawaited(exits.tell(reporter.sender, androidVersion)));
  return reporter;
}

/// Hears what Flutter caught and what nobody did, and leaves both to whoever heard them before.
void _listen(FaultReporter reporter) {
  final earlierFlutterHandler = FlutterError.onError;
  FlutterError.onError = (details) {
    final kind = details.library == ourLibrary ? FaultKind.handled : FaultKind.framework;
    // A silent one is expected, such as a picture that didn't load.
    if (!details.silent) reporter.report(kind, details.exception, details.stack);
    earlierFlutterHandler?.call(details);
  };
  final earlierHandler = PlatformDispatcher.instance.onError;
  PlatformDispatcher.instance.onError = (error, stack) {
    reporter.report(FaultKind.uncaught, error, stack);
    return earlierHandler?.call(error, stack) ?? false;
  };
}

/// Hears a provider that failed. Riverpod keeps its error for whoever reads the provider, so an
/// answer that changed its shape would break a screen without anyone knowing (architect A-1).
final class FaultProviderObserver extends ProviderObserver {
  const FaultProviderObserver(this._reporter);

  final FaultReporter _reporter;

  @override
  void providerDidFail(ProviderObserverContext context, Object error, StackTrace stackTrace) =>
      _reporter.report(FaultKind.handled, error, stackTrace);
}
