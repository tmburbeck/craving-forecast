#!/usr/bin/env bash
# Proves a backup brings Salus back: makes an account, backs up, restores into an empty database, starts a second server
# on that and signs in there. Uses only throwaway databases on a local Postgres server.
#   backup-test.sh <postgres server address, no database> <its database name> <address of the running Salus server> <command that starts a server>
# The command runs with ConnectionStrings__Salus set and must listen on port 5091. PG_IMAGE is passed on to backup.sh.
set -euo pipefail

server="$1"; live="$2"; api="$3"; start="$4"
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
second=""
trap 'rm -rf "$work"; [ -z "$second" ] || kill "$second" 2>/dev/null || true' EXIT
case "$server" in *@127.0.0.1:*|*@localhost:*) ;; *) echo "Only for a local server." >&2; exit 1 ;; esac

sql() { if [ -n "${PG_IMAGE:-}" ]; then docker run --rm --network host "$PG_IMAGE" psql "$server/postgres" -Xqc "$1"; else psql "$server/postgres" -Xqc "$1"; fi; }
post() { curl -fsS --max-time 30 -H 'Content-Type: application/json' "$@"; }
token() { post "$1/api/auth/login" -d "$account" | jq -re .accessToken; }

export PASSPHRASE="only for this test, not a secret"
account='{"email":"backup-test@example.com","password":"correct horse battery"}'
post "$api/api/auth/register" -d "$account" > /dev/null
auth="Authorization: Bearer $(token "$api")"
post "$api/api/me/profile" -H "$auth" -d '{"wakeHour":7,"bedHour":23,"schedule":"Office","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","timeZoneId":"UTC"}' > /dev/null
post -X PUT "$api/api/me/go-tos" -H "$auth" -d '{"foods":["Toast with peanut butter"],"activities":[]}' > /dev/null

for db in backup_scratch backup_restored; do sql "DROP DATABASE IF EXISTS $db"; sql "CREATE DATABASE $db"; done
DATABASE="$server/$live" SCRATCH="$server/backup_scratch" bash "$here/backup.sh" save "$work/salus.backup"

echo "A wrong passphrase must not open it, and a restore must not overwrite anything:"
if PASSPHRASE=wrong DATABASE="$server/backup_restored" bash "$here/backup.sh" restore "$work/salus.backup"; then echo "It opened." >&2; exit 1; fi
if DATABASE="$server/$live" bash "$here/backup.sh" restore "$work/salus.backup"; then echo "It overwrote." >&2; exit 1; fi

DATABASE="$server/backup_restored" bash "$here/backup.sh" restore "$work/salus.backup"
ConnectionStrings__Salus="$server/backup_restored" bash -c "$start" & second=$!
for _ in $(seq 1 60); do curl -fsS http://127.0.0.1:5091/api/health > /dev/null 2>&1 && break; sleep 1; done

restored="Authorization: Bearer $(token http://127.0.0.1:5091)"
curl -fsS -H "$restored" http://127.0.0.1:5091/api/me/profile | grep -q "Toast with peanut butter"
# The keys that sign people in came back too, so nobody is signed out by a restore.
curl -fsS -H "$auth" http://127.0.0.1:5091/api/me | grep -q "backup-test@example.com"
echo "The restored copy works: the account signs in with its password, still has its answers, and was never signed out."
