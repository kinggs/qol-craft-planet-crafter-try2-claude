#!/usr/bin/env bash
# Prints the game folder used for compile-time references. Override with PLANET_CRAFTER_PATH.
set -euo pipefail
printf '%s\n' "${PLANET_CRAFTER_PATH:-$HOME/.local/share/Steam/steamapps/common/The Planet Crafter}"
