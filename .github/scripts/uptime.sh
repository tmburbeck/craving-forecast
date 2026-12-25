#!/usr/bin/env bash
# Checks that Salus answers: the web app, the server and its database, and that it can send email. It opens a GitHub issue when something doesn't,
# and closes that issue when all of it does. The issue is public, so it says only which part didn't answer.
#   uptime.sh <address of the site>
# Needs GH_TOKEN and GITHUB_REPOSITORY. TRIES and WAIT (seconds between tries) are for testing.
set -euo pipefail

site="${1%/}"
title="Salus has a problem"

# Prints what's wrong, or nothing.
look() {
  local page status
  page="$(curl -sS --max-time 60 "$site/" 2>/dev/null || true)"
  grep -q '<title>Salus</title>' <<<"$page" || { echo "The web app didn't load."; return; }
  # The free server can take a minute to wake up.
  status="$(curl -s --max-time 90 -o /dev/null -w '%{http_code}' "$site/api/health" || true)"
  [ "$status" = 200 ] || { echo "The web app loads, but the server isn't answering."; return; }
  status="$(curl -s --max-time 60 -o /dev/null -w '%{http_code}' "$site/api/health/database" || true)"
  case "$status" in 000|5??) echo "The server is up, but its database isn't answering."; return ;; esac
  status="$(curl -s --max-time 60 -o /dev/null -w '%{http_code}' "$site/api/health/email" || true)"
  [ "$status" != 503 ] || echo "Salus is up, but it can't send email. \`/api/health/email\` says why."
}

for try in $(seq 1 "${TRIES:-4}"); do
  [ "$try" = 1 ] || sleep "${WAIT:-60}" # long enough to sit out a deploy
  wrong="$(look)"
  [ -n "$wrong" ] || break
  echo "Try $try: $wrong"
done

issues="repos/$GITHUB_REPOSITORY/issues"
open="$(gh api "$issues?state=open&creator=github-actions%5Bbot%5D&per_page=100" | jq --arg t "$title" -r 'map(select(.title == $t and (has("pull_request") | not))) | .[0].number // empty')"

if [ -n "$wrong" ] && [ -z "$open" ]; then
  gh api "$issues" -f title="$title" -f body="$wrong

Start with the server's page in Render, then Supabase, Cloudflare and Brevo. This issue closes itself once all is well." --jq .html_url
elif [ -z "$wrong" ] && [ -n "$open" ]; then
  gh api "$issues/$open/comments" -f body="Salus is working again." --jq .html_url
  gh api -X PATCH "$issues/$open" -f state=closed --jq .state
else
  echo "${wrong:-Salus is up.}"
fi
