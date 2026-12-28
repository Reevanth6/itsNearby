import '../l10n/generated/app_localizations.dart';

const _minuteSeconds = 60;
const _hourSeconds = 3600;

/// How long to wait before trying again, in seconds, minutes or hours, rounded up, as the web's
/// wait-text.ts: "15 minutes", never "866 s".
String waitText(AppLocalizations strings, int seconds) => switch (seconds) {
  < _minuteSeconds => strings.waitSeconds(seconds),
  < _hourSeconds => strings.waitMinutes((seconds / _minuteSeconds).ceil()),
  _ => strings.waitHours((seconds / _hourSeconds).ceil()),
};
