#!/usr/bin/env bash
# Builds the web app into cloudflare/dist, ready to upload.
#   bash cloudflare/build.sh https://salus-example.pages.dev
set -euo pipefail
address="${1:?Give the address the web app will be served from}"
address="${address%/}"
cd "$(dirname "$0")/.."

(cd web && npm ci && npm run build)
rm -rf cloudflare/dist
cp -r web/dist cloudflare/dist
# Link previews need absolute addresses.
sed -i "s#https://salus-tmburbeck\.pages\.dev#${address}#g" cloudflare/dist/index.html
grep -q "content=\"${address}/og-image.png\"" cloudflare/dist/index.html
