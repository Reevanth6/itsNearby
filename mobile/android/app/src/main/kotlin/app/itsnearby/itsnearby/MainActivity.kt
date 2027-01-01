package app.itsnearby.itsnearby

import android.view.WindowManager
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterActivity() {
    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        ExitRecords(applicationContext).answerOn(flutterEngine.dartExecutor.binaryMessenger)
        // lib/core/screen_privacy.dart: a screen that shows a sign-in code or a claim's documents is kept
        // out of screenshots, recordings and the recent apps thumbnail while it is open.
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, SCREEN_PRIVACY_CHANNEL)
            .setMethodCallHandler { call, result ->
                if (call.method != "setSecure") {
                    result.notImplemented()
                    return@setMethodCallHandler
                }
                if (call.arguments == true) {
                    window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
                } else {
                    window.clearFlags(WindowManager.LayoutParams.FLAG_SECURE)
                }
                result.success(null)
            }
    }

    private companion object {
        const val SCREEN_PRIVACY_CHANNEL = "app.itsnearby/screen_privacy"
    }
}
