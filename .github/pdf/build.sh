#!/usr/bin/env bash
# Builds one PDF per guide page from docs/*.md.
# Needs pandoc and WeasyPrint (pip install weasyprint).
# Usage: bash .github/pdf/build.sh [output folder] [tag or branch for the links]
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
docs="$root/docs"
out="${1:-$root/build/pdf}"
ref="${2:-main}"
mkdir -p "$out"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

# page in docs/ : PDF file name : title
pages=(
  "user-guide.md:Sildar-Tools-User-Guide.pdf:Sildar Tools: start here"
  "tt.md:Toggle-Tweak-Guide.pdf:Toggle Tweak guide"
  "ct.md:Component-Tweak-Guide.pdf:Component Tweak guide"
  "te.md:Texture-Extractor-Guide.pdf:Texture Extractor guide"
)

for entry in "${pages[@]}"; do
  IFS=":" read -r src pdf title <<<"$entry"
  if [ ! -f "$docs/$src" ]; then
    echo "Skipped $src: not found" >&2
    continue
  fi
  pandoc "$docs/$src" \
    --from gfm --to html5 --standalone \
    --lua-filter "$here/filter.lua" \
    --metadata pagetitle="$title" \
    --metadata ref="$ref" \
    --css "$here/guide.css" \
    --output "$tmp/${src%.md}.html"
  python3 -m weasyprint --base-url "$docs/" "$tmp/${src%.md}.html" "$out/$pdf"
  echo "Built $out/$pdf"
done
