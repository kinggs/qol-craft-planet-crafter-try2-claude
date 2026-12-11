# Development

## Toolchain

Pinned in `mise.toml` (`dotnet` SDK, `shellcheck`). Run `mise trust && mise install` once in a
fresh clone. The Makefile prepends `mise bin-paths`, so it works in non-interactive shells.

## Game references

The plugin compiles against the locally installed game and BepInEx 5 (`Private=false`; nothing is
copied to the output). Default location:
`$HOME/.local/share/Steam/steamapps/common/The Planet Crafter`. Override with either

```sh
make verify PLANET_CRAFTER_PATH="/path/to/The Planet Crafter"
dotnet build src/QolCraft -p:PlanetCrafterPath="/path/to/The Planet Crafter"
```

A missing game or BepInEx fails the build with that hint (`ValidateGameReferences`).
`make test` and `make verify-and-fix` need no game files.

## Version stamping

`version.txt` line 1 is the semver. The build generates `src/QolCraft/obj/BuildStamp.g.cs` with
`b<commit-count>.<short-sha>` (plus `.dirty` when tracked files are modified, `b0.local` outside
git). `DisplayVersion` is `<semver>+b<N>.<sha>`; it is logged at startup, shown in the Options
`STATUS` header, exchanged in `Hello`/`HelloAck`, written to the packaged `version.txt` and used
in the zip filename. Commit before the final `make verify` so the stamp names a real commit.

## Paths at runtime

| What | Where |
|---|---|
| Plugin | `<game>/BepInEx/plugins/QolCraft/QolCraft.dll` |
| Config | `<game>/BepInEx/config/qolcraft.planetcrafter.cfg` |
| Lock sidecars | `<game>/BepInEx/config/QolCraft/locks/save-<save file name>.txt` (host/solo), `guest-<hash>.txt` (guest) |
| Log | `<game>/BepInEx/LogOutput.log` |

A changed default in code does **not** overwrite an existing `.cfg`. Delete the `.cfg` (or use
`scripts/install.sh --yes --fresh`) when testing fresh defaults.

## Inspecting the game

Decompile to a scratch folder outside the repo (for example with a throwaway project referencing
`ICSharpCode.Decompiler`). Never commit the output. Record the Steam build id with every finding
in the repo-local skill.

## Adding a setting

Bind it in `Engine/ModConfig.cs`, add a row in `Engine/OptionsTab.cs`, and if it affects host-side
planning carry it in `QuickDepositRequest` and clamp it in `Logic/PolicyClamp.cs` with a test.
