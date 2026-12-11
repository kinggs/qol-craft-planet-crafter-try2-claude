#!/usr/bin/env bash
# Stages the plugin folder and writes dist/<name>-<run-label>-<display-version>.zip.
# Uses the zip CLI from inside the staging folder so every entry path is POSIX (forward slashes).
# Never touches the game folder.
set -euo pipefail
dist="${1:?usage: package.sh <dist-dir> <run-label>}"
label="${2:?usage: package.sh <dist-dir> <run-label>}"
root="$(cd "$(dirname "$0")/.." && pwd)"
dll="$root/src/QolCraft/bin/Release/QolCraft.dll"
display="$(tr -d '[:space:]' < "$root/src/QolCraft/obj/display-version.txt")"
[ -f "$dll" ] || { echo "❌ PACKAGE: $dll missing"; echo "   fix with: make build"; exit 1; }
[ -n "$display" ] || { echo "❌ PACKAGE: empty display version"; echo "   fix with: make build"; exit 1; }

stage="$root/build/stage"
rm -rf "$stage"
mkdir -p "$stage/QolCraft" "$root/$dist"
cp "$dll" "$stage/QolCraft/QolCraft.dll"
cp "$root/LICENSE" "$stage/QolCraft/LICENSE.txt"
{
  echo "$display"
  echo "run-label: $label"
  echo "qol-craft: $(sed -n 's/^qol-craft: //p' "$root/version.txt")"
  echo "branch: $(git -C "$root" symbolic-ref --short HEAD 2>/dev/null || echo local)"
  echo "built: $(date -u +%Y-%m-%dT%H:%M:%SZ)"
} > "$stage/QolCraft/version.txt"

zip_path="$root/$dist/qol-craft-planet-crafter-$label-$display.zip"
rm -f "$root/$dist/qol-craft-planet-crafter-$label-"*.zip
(cd "$stage" && zip -q -r -X "$zip_path" QolCraft)
echo "✅ PACKAGE: PASSED ($dist/$(basename "$zip_path"), DisplayVersion $display)"
