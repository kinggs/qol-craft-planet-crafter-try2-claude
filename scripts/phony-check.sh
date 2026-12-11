#!/usr/bin/env bash
# Fails when "##"-documented targets and .PHONY disagree in either direction.
set -euo pipefail
f="${1:-Makefile}"
[ -f "$f" ] || { echo "❌ PHONY-CHECK: no such Makefile: $f"; echo "   usage: make phony-check [FILE=path/to/Makefile]"; exit 1; }
awk -v file="$f" '
  mode == "" && /^\.PHONY[ \t]*:/ { mode = "phony"; sawphony = 1; sub(/^\.PHONY[ \t]*:/, "") }
  mode == "" && /^PHONY_EXEMPT[ \t]*[:?+]*=/ { mode = "exempt"; sub(/^PHONY_EXEMPT[ \t]*[:?+]*=/, "") }
  mode != "" {
    cont = ($0 ~ /\\[ \t]*$/); sub(/\\[ \t]*$/, "")
    n = split($0, a, /[ \t]+/)
    for (i = 1; i <= n; i++) if (a[i] != "") {
      if (mode != "phony") exempt[a[i]] = 1
      else if (!(a[i] in phony)) { phony[a[i]] = 1; porder[++nphony] = a[i] } }
    if (!cont) mode = ""
    next }
  /^[A-Za-z0-9_][A-Za-z0-9_.-]*[ \t]*:[^=]*##/ {
    name = $0; sub(/[ \t]*:.*/, "", name)
    if (!(name in doc)) { doc[name] = 1; order[++ndoc] = name } }
  END {
    if (ndoc == 0) { print "❌ PHONY-CHECK: found no \"##\"-documented targets in " file; exit 1 }
    if (!sawphony) { print "❌ PHONY-CHECK: " file " declares no .PHONY line"; exit 1 }
    for (i = 1; i <= ndoc; i++) { t = order[i]; if (t in phony || t in exempt) continue; missing = missing " " t; nmiss++ }
    for (i = 1; i <= nphony; i++) { t = porder[i]; if (t in doc || t in exempt) continue; undoc = undoc " " t; nundoc++ }
    if (nmiss) { print "❌ PHONY-CHECK: documented target(s) missing from .PHONY:" missing; print "   fix: add them to .PHONY in " file }
    if (nundoc) { print "❌ PHONY-CHECK: .PHONY entry(s) with no \"##\" description:" undoc; print "   fix: document them or list them in PHONY_EXEMPT" }
    if (nmiss || nundoc) exit 1
    printf "✅ PHONY-CHECK: PASSED (%d documented target(s) and %d .PHONY entr(y|ies) agree in %s)\n", ndoc, nphony, file }' "$f"
