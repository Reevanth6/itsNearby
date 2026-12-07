#!/usr/bin/env bash
# The release APK asks for exactly the permissions in tool/release-permissions.txt (D029, LOC-01.2):
# a plugin that adds one, background location above all, fails the build.
# Usage (from mobile/): bash tool/check_release_permissions.sh [path/to/app-release.apk]
set -euo pipefail

apk=${1:-build/app/outputs/flutter-apk/app-release.apk}
aapt2=$(ls -d "$ANDROID_HOME"/build-tools/*/aapt2 | sort -V | tail -n 1)

# Both ways a manifest can ask: uses-permission and uses-permission-sdk-23 (Android 6+ only).
# androidx.core declares and uses its own signature permission for unexported receivers; it grants
# the app nothing, so it is left out of the list.
actual=$("$aapt2" dump permissions "$apk" \
  | sed -nE "s/^uses-permission(-sdk-23)?: name='([^']*)'.*/\2/p" \
  | { grep -v '\.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION$' || true; } \
  | sort)
# A Windows checkout may give the list CRLF line endings.
expected=$(tr -d '\r' < tool/release-permissions.txt | grep -v '^#' | sort)

# The app always asks for INTERNET: reading none means aapt2's output changed, not a clean APK.
if [ -z "$actual" ]; then
  echo "No permissions read from $apk: check aapt2's 'dump permissions' output." >&2
  exit 1
fi

if [ "$actual" != "$expected" ]; then
  echo "The release APK's permissions differ from tool/release-permissions.txt (< expected, > APK):" >&2
  diff <(echo "$expected") <(echo "$actual") >&2 || true
  exit 1
fi
echo "Release APK permissions as expected:" $actual
