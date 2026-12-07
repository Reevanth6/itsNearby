#!/usr/bin/env bash
# The release APK asks for exactly the permissions in tool/release-permissions.txt (D029, LOC-01.2):
# a plugin that adds one, background location above all, fails the build.
# Usage (from mobile/): bash tool/check_release_permissions.sh [path/to/app-release.apk]
set -euo pipefail

apk=${1:-build/app/outputs/flutter-apk/app-release.apk}
aapt2=$(ls -d "$ANDROID_HOME"/build-tools/*/aapt2 | sort -V | tail -n 1)

# androidx.core declares and uses its own signature permission for unexported receivers; it grants
# the app nothing, so it is left out of the list.
actual=$("$aapt2" dump permissions "$apk" \
  | sed -n "s/^uses-permission: name='\([^']*\)'.*/\1/p" \
  | grep -v '\.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION$' \
  | sort)
expected=$(grep -v '^#' tool/release-permissions.txt | sort)

if [ "$actual" != "$expected" ]; then
  echo "The release APK's permissions differ from tool/release-permissions.txt (< expected, > APK):" >&2
  diff <(echo "$expected") <(echo "$actual") >&2 || true
  exit 1
fi
echo "Release APK permissions as expected:" $actual
