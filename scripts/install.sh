#!/usr/bin/env bash
# Coordinator-only: installs the dist zip into a local game folder for live testing.
# NOT part of `make verify`, and NOT to be run while parallel evaluation runs share one game
# install (qol-craft live-testing guide, Stage E). Requires an explicit --yes.
#
#   scripts/install.sh --yes            install dist/*.zip into $PLANET_CRAFTER_PATH (or the default Steam path)
#   scripts/install.sh --yes --fresh    also remove this mod's .cfg and lock sidecars (fresh-default testing)
#   scripts/install.sh --uninstall --yes
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
game="$("$here/game-path.sh")"
plugins="$game/BepInEx/plugins"
config="$game/BepInEx/config"
yes=0; fresh=0; uninstall=0
for arg in "$@"; do
  case "$arg" in
    --yes) yes=1 ;;
    --fresh) fresh=1 ;;
    --uninstall) uninstall=1 ;;
    *) echo "unknown argument: $arg"; exit 1 ;;
  esac
done
[ "$yes" -eq 1 ] || { echo "Refusing to touch the game folder without --yes."; echo "Target: $plugins"; exit 1; }
[ -d "$game/BepInEx/core" ] || { echo "BepInEx 5 not found in: $game"; exit 1; }

rm -rf "$plugins/QolCraft"
if [ "$fresh" -eq 1 ] || [ "$uninstall" -eq 1 ]; then
  rm -f "$config/qolcraft.planetcrafter.cfg"
  rm -rf "$config/QolCraft"
fi
if [ "$uninstall" -eq 1 ]; then echo "Uninstalled QoL-Craft from $game"; exit 0; fi

shopt -s nullglob
zips=("$here/../dist"/*.zip)
[ "${#zips[@]}" -eq 1 ] || { echo "Expected exactly one zip in dist/ — run: make verify"; exit 1; }
mkdir -p "$plugins"
unzip -q -o "${zips[0]}" -d "$plugins"

# Unity 6 + BepInEx 5: HideManagerGameObject = false hangs GUI launches on a black screen.
cfg="$config/BepInEx.cfg"
if [ -f "$cfg" ] && grep -q '^HideManagerGameObject = false' "$cfg"; then
  sed -i 's/^HideManagerGameObject = false/HideManagerGameObject = true/' "$cfg"
  echo "Set HideManagerGameObject = true in BepInEx.cfg"
elif [ ! -f "$cfg" ]; then
  echo "NOTE: $cfg does not exist yet. Launch once, quit, then set HideManagerGameObject = true."
fi
echo "Installed: $(head -1 "$plugins/QolCraft/version.txt") into $plugins/QolCraft"
