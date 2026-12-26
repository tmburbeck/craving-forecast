#!/usr/bin/env bash
# Opens the app in an iPhone simulator, checks it stays open, and takes screenshots.
# Usage: ios-launch-check.sh <path to .app> <screenshot folder>
set -euo pipefail
app=$1
shots=$2
id=com.tmburbeck.salus
mkdir -p "$shots"

phone=$(xcrun simctl list devices available -j | python3 -c '
import json, re, sys
found = []  # numbered models only: a folding iPhone has two screens, and a screenshot has to name one
for runtime, devices in json.load(sys.stdin)["devices"].items():
    m = re.search(r"iOS-(\d+)-(\d+)", runtime)
    if m:
        found += [((int(m[1]), int(m[2])), d["name"], d["udid"]) for d in devices if re.match(r"iPhone \d", d["name"])]
if not found:
    sys.exit("No iPhone simulator is installed.")
best = max(found)
print(best[1], "on iOS", ".".join(map(str, best[0])), file=sys.stderr)
print(best[2])')

xcrun simctl boot "$phone"
xcrun simctl bootstatus "$phone" -b
xcrun simctl install "$phone" "$app"
# Point the app at an address with no server, so this check can never touch the live one.
launched=$(SIMCTL_CHILD_SALUS_API_URL=http://localhost:9/ xcrun simctl launch "$phone" "$id")
pid=${launched##* }
echo "Started as process $pid"

sleep 2
xcrun simctl io "$phone" screenshot "$shots/iphone-opening.png"
sleep 23
xcrun simctl io "$phone" screenshot "$shots/iphone-welcome.png"

# Simulator apps are ordinary Mac processes, so a crash shows up as a missing one.
if ! kill -0 "$pid" 2>/dev/null; then
  echo "The app closed after opening. Its last log lines:" >&2
  xcrun simctl spawn "$phone" log show --last 2m --style compact --predicate 'process == "CravingForecast.Mobile"' | tail -60 >&2
  exit 1
fi
echo "Still open after 25 seconds."

# What the app icon's "Check in" opens. Holding an icon can't be scripted, so this starts at the step after the tap.
SIMCTL_CHILD_SALUS_API_URL=http://localhost:9/ SIMCTL_CHILD_SALUS_SCREEN=icon-check-in \
  xcrun simctl launch --terminate-running-process "$phone" "$id"
sleep 16
xcrun simctl io "$phone" screenshot "$shots/iphone-icon-check-in.png"

# Screens this script can't tap its way to. Today shows an example day. SALUS_SCREEN only works in debug builds.
for screen in slide-2 slide-3 sign-up sign-in quiz today today-night today-question \
  today-helped today-checkout today-fullness today-comfort today-lower today-offers today-tip today-ideas today-feel today-sleep glp-off glp-on glp-care \
  check-in-ask check-in-hunger check-in-eat check-in-pull check-in-wave check-in-choices check-in-done insights insights-lower insights-helping quiz-answers go-tos delete-account today-vesta vesta vesta-type vesta-end \
  turn-check-in turn-petals turn-tab vine-card \
  week-1 week-2 week-3 week-4 week-5 week-6 week-7 \
  ocean-today ocean-today-night ocean-today-offers ocean-today-vesta ocean-insights-look ocean-check-in-pull ocean-check-in-wave ocean-check-in-done ocean-vesta ocean-week-2; do
  SIMCTL_CHILD_SALUS_API_URL=http://localhost:9/ SIMCTL_CHILD_SALUS_SCREEN=$screen \
    xcrun simctl launch --terminate-running-process "$phone" "$id"
  sleep 16 # a busy Mac can still be showing the launch screen after 8
  xcrun simctl io "$phone" screenshot "$shots/iphone-$screen.png"
done
for screen in your-account; do
  SIMCTL_CHILD_SALUS_API_URL=http://localhost:9/ SIMCTL_CHILD_SALUS_SCREEN=$screen \
    xcrun simctl launch --terminate-running-process "$phone" "$id"
  sleep 16
  xcrun simctl io "$phone" screenshot "$shots/iphone-$screen.png"
done
xcrun simctl shutdown "$phone"
