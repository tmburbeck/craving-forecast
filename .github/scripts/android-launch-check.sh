#!/usr/bin/env bash
# Opens the app in the running Android emulator, then checks that Salus can ask for Health Connect and read a night from it.
# Usage: android-launch-check.sh <path to .apk> <screenshot folder>
set -euo pipefail
apk=$1
shots=$2
id=com.tmburbeck.salus
mkdir -p "$shots"

shot() { adb exec-out screencap -p > "$shots/android-$1.png"; }
screen() { adb exec-out uiautomator dump /dev/tty 2>/dev/null || true; }
# Taps the first thing on screen whose words match, if there is one.
tap() {
  local at
  at=$(screen | python3 -c '
import re, sys
for node in re.findall(r"<node [^>]*>", sys.stdin.read()):
    words = re.search(r" text=\"([^\"]*)\"", node)
    if words and re.fullmatch(sys.argv[1], words[1]):
        a, b, c, d = map(int, re.search(r"bounds=\"\[(\d+),(\d+)\]\[(\d+),(\d+)\]\"", node).groups())
        print((a + c) // 2, (b + d) // 2)
        break' "$1")
  [ -n "$at" ] || return 1
  # shellcheck disable=SC2086 # two numbers
  adb shell input tap $at
}
fail() { shot failed; echo "$1" >&2; adb logcat -d -t 400 >&2; exit 1; }

adb shell cmd connectivity airplane-mode enable # so this check can never touch the live server
# Around midday, so the example night is over whenever this runs. (Etc/GMT+5 is five hours behind.)
adb shell cmd alarm set-timezone "Etc/GMT$(printf %+d $((10#$(date -u +%H) - 12)))"
adb install -r "$apk"
main=$(adb shell cmd package resolve-activity --brief "$id" | tail -1 | tr -d '\r')

adb logcat -c; (adb logcat > logcat.txt 2>&1 &)
adb shell am start -W -n "$main"
for i in 1 2 3 4 5; do sleep 4; adb shell "top -b -n1 -m6 | tail -7; dumpsys gfxinfo $id | grep -E 'Total frames|Janky frames:|50th|TOTAL|Total GPU|Total memory|kB'" || true; pgrep -a qemu | cut -c1-80; free -m | sed -n 2p; done
shot welcome
adb shell pidof "$id" > /dev/null || fail "The app closed after opening."

# Health Connect asks people itself, on its own screen. This turns everything on there, first to read as Salus does and then
# to save the example night, which only debug builds can.
adb shell am force-stop "$id"
adb shell am start -W -n "$main" -e SALUS_SCREEN health
asked=
for _ in $(seq 40); do
  sleep 3
  now=$(screen)
  if grep -q 'text="Allowed' <<< "$now"; then break; fi
  if grep -q 'text="Failed' <<< "$now"; then fail "$(grep -o 'text="Failed[^"]*' <<< "$now")"; fi
  tap 'Get started' && continue # Health Connect's own welcome, the first time
  if tap 'Allow all'; then sleep 1; [ -n "$asked" ] || shot health-asks; asked=1; tap 'Allow' || true; fi
done
shot health
said=$(screen | grep -o 'text="Allowed[^"]*' || true)
echo "${said:-No answer from Health Connect.}"
[ -n "$asked" ] || fail "Health Connect never asked."
[[ $said == *"Allowed True"*"Sleep Ok, steps High."* ]] || fail "Salus didn't read the example night."

# The privacy link on Health Connect's screen has to open our policy. Only Android itself may use it, hence root.
adb root
adb wait-for-device
adb logcat -c
privacy=$(adb shell cmd package query-activities --brief -a android.intent.action.VIEW_PERMISSION_USAGE -c android.intent.category.HEALTH_PERMISSIONS |
  tr -d ' \r' | grep "^$id/") || fail "Health Connect can't find the privacy link."
adb shell am start -n "$privacy"
sleep 8
shot health-privacy
adb logcat -d | grep -q 'START.*act=android.intent.action.VIEW dat=https://salus' || fail "The privacy policy didn't open."
