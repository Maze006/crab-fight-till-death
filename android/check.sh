#!/bin/bash
# Plays the app on an Android emulator, for GitHub Actions: in the app, then over
# the home screen, then stopped with the STOP button. Fails if any of it doesn't happen.
set -u
APP=io.github.maze006.crabfight
OUT=android/check
mkdir -p $OUT
fail() {
  echo "FAILED: $1"
  for f in $OUT/*.raw; do echo "$f: $(python3 android/look.py top $f)"; done
  adb logcat -d > $OUT/logcat.txt
  grep -E "CrabFight|AndroidRuntime|monodroid|mono-rt|DOTNET|crabfight" $OUT/logcat.txt | tail -80
  exit 1
}
shot() { adb exec-out screencap > $OUT/$1.raw; adb exec-out screencap -p > $OUT/$1.png; }

# A freshly started emulator often shows a "not responding" popup that dims the whole screen.
adb shell settings put global hide_error_dialogs 1
sleep 30
adb shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS > /dev/null
adb shell input keyevent KEYCODE_BACK

APK=$(ls android/out/*-Signed.apk | head -1)
echo "Installing $APK"
adb install -r "$APK" || fail "install"
adb shell input keyevent KEYCODE_HOME
sleep 5
adb shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS > /dev/null
sleep 2
shot home
echo "Home screen: $(python3 android/look.py top $OUT/home.raw)"

adb logcat -c
adb shell am start -W -n $APP/.MainActivity || fail "start"
sleep 20
adb shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS > /dev/null
# Three looks a few seconds apart, as a crab can be off in a corner or knocked out for a moment.
most_orange=0; most_blue=0
for n in 1 2 3; do
  shot app$n
  read orange blue red rx ry < <(python3 android/look.py colors $OUT/app$n.raw)
  echo "In the app, look $n: $orange orange and $blue blue pixels"
  [ "$orange" -gt "$most_orange" ] && most_orange=$orange
  [ "$blue" -gt "$most_blue" ] && most_blue=$blue
  sleep 4
done
python3 android/look.py thumb $OUT/app2.raw
[ "$most_orange" -gt 150 ] && [ "$most_blue" -gt 150 ] || fail "no crabs in the app"
adb logcat -d -s CrabFight:I | tail -3

# Over other apps, as allowed in Settings
adb shell appops set $APP SYSTEM_ALERT_WINDOW allow
adb shell am start -n $APP/.MainActivity --ez loose true || fail "letting them loose"
sleep 20
adb shell input keyevent KEYCODE_HOME
sleep 10
adb shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS > /dev/null
sleep 2
shot over
read orange blue red rx ry < <(python3 android/look.py colors $OUT/over.raw)
changed=$(python3 android/look.py differ $OUT/home.raw $OUT/over.raw)
echo "Over the home screen: $changed pixels changed, STOP button $red pixels at $rx,$ry"
python3 android/look.py thumb $OUT/over.raw
adb shell dumpsys activity services $APP | grep -q CrabService || fail "the service isn't running"
[ "$changed" -gt 1500 ] || fail "no crabs over the home screen"
[ "$red" -gt 100 ] || fail "no STOP button"
adb logcat -d -s CrabFight:I | grep overlay | tail -2
adb logcat -d -s CrabFight:I | grep -q "overlay frames=[1-9]" || fail "the crabs over other apps aren't moving"

# The STOP button ends it
adb shell input tap $rx $ry
sleep 5
shot stopped
if adb shell dumpsys activity services $APP | grep -q "ServiceRecord.*CrabService"; then fail "STOP didn't end it"; fi
read orange blue red rx ry < <(python3 android/look.py colors $OUT/stopped.raw)
echo "After STOP: STOP button $red pixels"
python3 android/look.py thumb $OUT/stopped.raw
[ "$red" -lt 50 ] || fail "the STOP button is still there"

adb logcat -d > $OUT/logcat.txt
if grep -q "FATAL EXCEPTION" $OUT/logcat.txt; then fail "the app crashed"; fi
echo "all passed"
