#!/bin/bash
# Asks Play Protect, on an emulator with Google Play, what it thinks of each APK given.
# Only looks: it never presses "Install anyway".
adb shell settings put global package_verifier_enable 1
adb shell settings put global verifier_verify_adb_installs 1
adb shell settings put global package_verifier_user_consent 1
adb shell dumpsys package com.google.android.gms | grep -m1 versionName
adb shell dumpsys package com.android.vending | grep -m1 versionName
sleep 90 # Google Play finishes setting itself up
for apk in "$@"; do
  name=$(basename "$apk" .apk)
  echo "=================== $name"
  adb uninstall io.github.andreche42.micmate >/dev/null 2>&1
  adb logcat -c
  timeout 150 adb install "$apk" > "$name.txt" 2>&1 &
  job=$!
  for i in $(seq 1 24); do
    sleep 5
    adb exec-out uiautomator dump /dev/tty 2>/dev/null > ui.xml
    texts=$(grep -o ' text="[^"]\+"' ui.xml | tr '\n' ' ')
    if [ "$texts" != "$last" ]; then
      echo "[$i] $texts"; last=$texts
      adb exec-out screencap -p > "shots/$name-$i.png"
    fi
    if grep -q 'text="Scan app"' ui.xml; then
      read -r a b c d < <(grep -o 'text="Scan app"[^>]*bounds="[^"]*"' ui.xml | grep -o 'bounds=.*' | grep -o '[0-9]\+' | tr '\n' ' ')
      adb shell input tap $(((a + c) / 2)) $(((b + d) / 2))
    fi
    kill -0 $job 2>/dev/null || break
  done
  echo "adb: $(cat "$name.txt")"
  adb logcat -d | grep -iE 'verdict|VerificationCheck|APK Analysis|scan response|overallScanResult|VerifyApps|harmful|generic_malware|Verification package' | cut -c1-700 | tail -40
  adb shell input keyevent BACK; kill $job 2>/dev/null; wait $job 2>/dev/null
done
exit 0
