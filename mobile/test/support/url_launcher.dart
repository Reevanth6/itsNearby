import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

const _channel = MethodChannel('plugins.flutter.io/url_launcher');

/// Answers url_launcher's channel until the test ends: each link the app opens is added to the
/// list returned. [answer] says whether an app took the link (true by default); throwing in it
/// stands in for the platform refusing.
List<String> mockUrlLauncher({bool Function(String url)? answer}) {
  final opened = <String>[];
  final messenger = TestWidgetsFlutterBinding.ensureInitialized().defaultBinaryMessenger;
  messenger.setMockMethodCallHandler(_channel, (call) async {
    final url = (call.arguments as Map<Object?, Object?>)['url']! as String;
    opened.add(url);
    return answer?.call(url) ?? true;
  });
  addTearDown(() => messenger.setMockMethodCallHandler(_channel, null));
  return opened;
}
