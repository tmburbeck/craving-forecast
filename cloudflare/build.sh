#!/usr/bin/env bash
# Builds the web app into cloudflare/dist, ready to upload.
#   bash cloudflare/build.sh https://salus-example.pages.dev
set -euo pipefail
address="${1:?Give the address the web app will be served from}"
address="${address%/}"
cd "$(dirname "$0")/.."
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

dotnet publish src/CravingForecast.Web -c Release -o "$work"
rm -rf cloudflare/dist
cp -r "$work/wwwroot" cloudflare/dist
# Cloudflare compresses files itself.
find cloudflare/dist -type f \( -name '*.br' -o -name '*.gz' \) -delete
# Link previews need absolute addresses.
sed -i -E "s#https://[a-z0-9.-]+\.azurewebsites\.net#${address}#g" cloudflare/dist/index.html
grep -q "content=\"${address}/og-image.png\"" cloudflare/dist/index.html
