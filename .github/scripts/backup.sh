#!/usr/bin/env bash
# Backs up the Salus database to one encrypted file, and restores it. Used by .github/workflows/backup.yml.
#   backup.sh save <file>      copies DATABASE, restores the copy into SCRATCH to prove it works, then encrypts it
#   backup.sh restore <file>   decrypts the file and restores it into DATABASE, which must not hold Salus yet
# DATABASE and SCRATCH are postgresql:// addresses. PASSPHRASE locks and unlocks the file.
# PG_IMAGE, such as postgres:17, runs Postgres's tools from that Docker image. They must be at least as new as the server.
set -euo pipefail
umask 077

mode="$1"; file="$2"
: "${DATABASE:?Set DATABASE to the postgresql:// address}"
: "${PASSPHRASE:?Set PASSPHRASE}"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# pg <address> <command using "$DB">: the address goes in by environment, so it never shows in a process list.
pg() {
  local db="$1"; shift
  if [ -n "${PG_IMAGE:-}" ]; then DB="$db" docker run --rm -i --network host -e DB "$PG_IMAGE" sh -c "$1"
  else DB="$db" sh -c "$1"; fi
}
ask() { pg "$1" "psql \"\$DB\" -v ON_ERROR_STOP=1 -XAtq" <<<"$2"; }

# How many rows the tables that matter hold, one "table count" per line.
rows() {
  ask "$1" "SELECT format('SELECT %L, count(*) FROM salus.%I;', table_name, table_name) FROM information_schema.tables WHERE table_schema = 'salus' ORDER BY 1" > "$work/count.sql"
  [ -s "$work/count.sql" ] || { echo "There's no Salus data in this database." >&2; return 1; }
  ask "$1" "$(cat "$work/count.sql")" | tr '|' ' '
}

holds_salus() { [ "$(ask "$1" "SELECT count(*) FROM information_schema.schemata WHERE schema_name = 'salus'")" != 0 ]; }

restore() { pg "$1" 'pg_restore --dbname="$DB" --no-owner --no-privileges --exit-on-error --single-transaction' < "$2"; }

lock() { gpg --batch --yes --quiet --pinentry-mode loopback --passphrase-fd 3 "$@" 3<<<"$PASSPHRASE"; }

case "$mode" in
  save)
    : "${SCRATCH:?Set SCRATCH to an empty database to test the copy in}"
    [ "${#PASSPHRASE}" -ge 20 ] || { echo "Use a passphrase of at least 20 characters." >&2; exit 1; }
    [ "$SCRATCH" != "$DATABASE" ] || { echo "SCRATCH must be a different database." >&2; exit 1; }
    if holds_salus "$SCRATCH"; then echo "SCRATCH already holds Salus data, so it isn't a scratch database." >&2; exit 1; fi

    rows "$DATABASE" > "$work/before"
    pg "$DATABASE" 'pg_dump "$DB" --schema=salus --format=custom --no-owner --no-privileges' > "$work/copy"
    rows "$DATABASE" > "$work/after"

    # People keep using Salus meanwhile, so a table may hold anything from its count before to its count after.
    restore "$SCRATCH" "$work/copy"
    rows "$SCRATCH" > "$work/restored"
    awk 'FILENAME ~ /before$/ { b[$1] = $2 } FILENAME ~ /after$/ { a[$1] = $2 } FILENAME ~ /restored$/ { r[$1] = $2 }
      END { for (t in b) { lo = b[t] < a[t] ? b[t] : a[t]; hi = b[t] < a[t] ? a[t] : b[t]
        if (!(t in r) || r[t] < lo || r[t] > hi) { print t ": expected " lo " to " hi ", restored " ((t in r) ? r[t] : "none"); bad = 1 } } exit bad }' \
      "$work/before" "$work/after" "$work/restored" || { echo "The restored copy doesn't match the database." >&2; exit 1; }

    # Lock it, then unlock it again, so a file that can't be opened is never kept.
    lock --symmetric --cipher-algo AES256 --output "$file" "$work/copy"
    lock --decrypt "$file" | cmp - "$work/copy"
    echo "Saved, and tested by restoring it: $(wc -l < "$work/restored") tables, $(stat -c %s "$file") bytes."
    ;;
  restore)
    if holds_salus "$DATABASE"; then
      echo "That database already holds Salus data, and a restore never overwrites any. Use a new, empty one." >&2; exit 1
    fi
    lock --decrypt --output "$work/copy" "$file"
    restore "$DATABASE" "$work/copy"
    echo "Restored $(rows "$DATABASE" | wc -l) tables."
    ;;
  *) echo "Use save or restore." >&2; exit 1 ;;
esac
