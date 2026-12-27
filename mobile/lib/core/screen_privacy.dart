import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

/// Keeps what is on screen out of screenshots, screen recordings and casting, and out of the
/// thumbnail in the recent apps list, while a screen that shows a sign-in code or a claim's
/// documents is open (security scan 2026-12-26; owner, 2026-12-27). Android only: the window's
/// FLAG_SECURE, set by MainActivity. Other platforms have no such switch, and nothing is asked of
/// them.
abstract final class ScreenPrivacy {
  /// The channel MainActivity answers.
  static const channel = MethodChannel('app.itsnearby/screen_privacy');

  /// The screens open now that ask for privacy: the window is private while there is one.
  static int _holders = 0;

  /// Starts a test from no screen open, whatever the test before it left behind.
  @visibleForTesting
  static void debugReset() => _holders = 0;

  /// A private screen opened.
  static Future<void> hold() async {
    _holders += 1;
    if (_holders == 1) await _set(isPrivate: true);
  }

  /// A private screen closed.
  static Future<void> release() async {
    _holders -= 1;
    if (_holders == 0) await _set(isPrivate: false);
  }

  static Future<void> _set({required bool isPrivate}) async {
    if (defaultTargetPlatform != TargetPlatform.android) return;
    try {
      await channel.invokeMethod<void>('setSecure', isPrivate);
    } on MissingPluginException {
      // No activity answers (a test, or the engine without its window): nothing to keep private.
    }
  }
}

/// Wraps a screen whose content must not be captured: private from when it is shown until it is
/// gone. A screen pushed on top of it stays private too, since this one is still there beneath.
class PrivateScreen extends StatefulWidget {
  const PrivateScreen({super.key, required this.child});

  final Widget child;

  @override
  State<PrivateScreen> createState() => _PrivateScreenState();
}

class _PrivateScreenState extends State<PrivateScreen> {
  @override
  void initState() {
    super.initState();
    // Nobody waits: the screen is drawn whether or not the window has answered yet.
    unawaited(ScreenPrivacy.hold());
  }

  @override
  void dispose() {
    unawaited(ScreenPrivacy.release());
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => widget.child;
}
