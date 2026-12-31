package app.itsnearby.itsnearby

import android.app.ActivityManager
import android.content.Context
import android.os.Build
import io.flutter.plugin.common.BinaryMessenger
import io.flutter.plugin.common.MethodChannel

/**
 * What Android keeps of the app's last ends, for lib/core/faults/app_exits.dart (ST-088 design 9.3).
 * It only hands over: which ends are faults, and which were told, is decided there. The end's
 * description and trace are never read, since both can hold text from the app's memory.
 */
class ExitRecords(private val context: Context) {
    private val activities get() = context.getSystemService(ActivityManager::class.java)
    private val marks get() = context.getSharedPreferences(MARKS_FILE, Context.MODE_PRIVATE)

    fun answerOn(messenger: BinaryMessenger) =
        MethodChannel(messenger, CHANNEL).setMethodCallHandler { call, result ->
            try {
                when (call.method) {
                    "mark" -> result.success(mark(call.arguments as String))
                    "read" -> result.success(read())
                    "told" -> {
                        told((call.arguments as Number).toLong())
                        // Not told's Unit, which the channel can't send.
                        result.success(null)
                    }
                    else -> result.notImplemented()
                }
            } catch (error: RuntimeException) {
                // Its type only: the message is Android's own text.
                result.error(error.javaClass.simpleName, null, null)
            }
        }

    /** Leaves the build beside this run's end, and answers the API level. */
    private fun mark(release: String): Int {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            try {
                activities.setProcessStateSummary(release.toByteArray())
            } catch (_: RuntimeException) {
                // Asked too often, says Android: the end is told without its build.
            }
        }
        return Build.VERSION.SDK_INT
    }

    private fun read(): Map<String, Any> = mapOf(
        "toldUntil" to marks.getLong(TOLD_UNTIL, 0),
        "exits" to if (Build.VERSION.SDK_INT < Build.VERSION_CODES.R) {
            emptyList()
        } else {
            activities.getHistoricalProcessExitReasons(context.packageName, 0, 0).map {
                mapOf(
                    "reason" to it.reason,
                    "at" to it.timestamp,
                    "release" to it.processStateSummary?.toString(Charsets.UTF_8),
                )
            }
        },
    )

    private fun told(until: Long) = marks.edit().putLong(TOLD_UNTIL, until).apply()

    private companion object {
        const val CHANNEL = "app.itsnearby/exits"

        // Left out of backups and transfers (res/xml, android_backup_rules_test.dart).
        const val MARKS_FILE = "FaultMarks"
        const val TOLD_UNTIL = "toldUntil"
    }
}
