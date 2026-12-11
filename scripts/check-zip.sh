#!/usr/bin/env bash
# Zip hygiene gate: exactly one zip, POSIX entry paths, expected files only, no game or loader
# DLLs, run label stamped in both the filename and version.txt.
set -euo pipefail
dist="${1:?usage: check-zip.sh <dist-dir> <run-label>}"
label="${2:?usage: check-zip.sh <dist-dir> <run-label>}"
fail() { echo "❌ ZIP-CHECK: $1"; echo "   fix with: make package"; exit 1; }

shopt -s nullglob
zips=("$dist"/*.zip)
[ "${#zips[@]}" -eq 1 ] || fail "expected exactly one zip in $dist/, found ${#zips[@]}"
zip_path="${zips[0]}"
case "$(basename "$zip_path")" in
  *"$label"*) ;;
  *) fail "zip filename does not carry the run label '$label'" ;;
esac

entries="$(unzip -Z1 "$zip_path")"
count="$(printf '%s\n' "$entries" | grep -c . || true)"
[ "$count" -gt 0 ] || fail "zip is empty"
if printf '%s\n' "$entries" | grep -Fq "\\"; then fail "backslash in an entry path (non-POSIX zip)"; fi
if printf '%s\n' "$entries" | grep -Eq '(^/|(^|/)\.\.(/|$))'; then fail "absolute or parent-relative entry path"; fi
expected=$'QolCraft/\nQolCraft/LICENSE.txt\nQolCraft/QolCraft.dll\nQolCraft/version.txt'
actual="$(printf '%s\n' "$entries" | sort)"
[ "$actual" = "$expected" ] || fail "unexpected contents: $(printf '%s' "$actual" | tr '\n' ' ')"

stamp="$(unzip -p "$zip_path" QolCraft/version.txt)"
display="$(printf '%s\n' "$stamp" | head -1)"
printf '%s\n' "$display" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+\+b[0-9]+\.[0-9a-z]+(\.dirty)?$' || fail "version.txt line 1 is not <semver>+b<N>.<sha>: '$display'"
printf '%s\n' "$stamp" | grep -qx "run-label: $label" || fail "version.txt does not carry run-label: $label"
case "$(basename "$zip_path")" in
  *"$display"*) ;;
  *) fail "zip filename does not match DisplayVersion $display" ;;
esac
unzip -tq "$zip_path" >/dev/null || fail "zip failed its integrity test"
echo "✅ ZIP-CHECK: PASSED ($count entries, POSIX paths, $display, $label) $zip_path"
