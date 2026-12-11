# QoL-Craft for The Planet Crafter — Attempt #2 (`try2-claude`)

> **Experimental parallel-evaluation run.** This is Attempt #2, run label **`try2-claude`**, of a
> Vanilla+ co-op-first quality-of-life mod for *The Planet Crafter*. It was built from the
> [`qol-craft`](https://github.com/kinggs/qol-craft) knowledge base pinned at commit
> **`0ef7ef00e8db212bd35176218c8355bb45f4f51d`**. The canonical `qol-craft-planet-crafter` name
> stays reserved until a run graduates.
>
> **Verification status: built and unit-tested only. It has never been launched in the game.**
> Live Stages A–D of the `qol-craft` live-testing guide are pending coordinator testing. See
> [`docs/Testing.md`](docs/Testing.md).

MIT licensed. BepInEx 5 plugin. No game files are committed or shipped.

## What it does (Tier 1 — Vanilla+ only)

Zero rule changes: same recipes, costs, timers and save format. Removing the mod leaves the
world loadable in vanilla, because nothing is written into the save.

| Catalog ID | Feature | Behaviour |
|---|---|---|
| `STO-4`, `INP-3` | **Quick Deposit** (`G`) | Deposits carried items into nearby player-built storage that **already holds the same item**. Works in the world and on the Inventory and Container screens; blocked in Chat, rename boxes, Pause, Options and every other window. Reports what moved and what was blocked: `Deposited 7: Iron x7 (full: Iron x3)`. |
| `STO-5` | **Bidirectional Target-Stock Restock** | The same key press then tops Oxygen, Water, Food (and optionally Purify) back up to per-category targets. Quality is data-driven from the game's own restore value, highest first; lower-tier extras are deposited first. Reports `low stock: Water x1` and `backpack full for restock`. |
| `STO-5` | **3-role Asymmetric Producer Pull** | Every container is classified `Excluded`, `CommunalStorage` (push + pull) or `ProducerOutput` (pull only: generators such as water collectors, and auto-crafters). Producers are drained before equal-quality lockers and are never deposited into. Growers, recipe converters, shredders, bins, optimisers, drone stations, rockets, display stands, item-filtered containers and any unrecognised machine are excluded. |
| `STO-6` | **Per-container exclusion** | A container whose text label contains `[private]` or the bare whole word `private` (case-insensitive: `Private`, `Iron (private)`) is skipped for deposit and restock. `Deprived` does not match. |
| `INV-2` | **`Alt+Click` item locking** | Locks one carried item (gold border + padlock badge, icon stays bright and usable). Locked items never deposit and count toward target stock. Locks live in a **per-save sidecar** under `BepInEx/config/QolCraft/locks/`, staged in memory and written **only from the game's save hook**, so quitting without saving rolls them back with the world. Zero custom save data. |
| — | **Options → QoL-Craft tab** | Cloned from the game's own controls, with a live `STATUS` header (build, run label, solo/co-op sync state, lock count). |
| — | **Telemetry** | Startup banner, one-line outcome per action on host and guest, and opt-in `DebugLogging` with scan counts and `Stopwatch` timings. |
| — | **Co-op protocol** | Opt-in `Hello`/`HelloAck` over Netcode named messages carrying the auto-stamped `DisplayVersion`. The host never sends first, so vanilla peers see no custom traffic. Guests send intent; the host validates, clamps, executes atomically and replies. |

Defaults: reach `20 m`, line of sight off (matches vanilla base automation), targets Water 1 /
Oxygen 1 / Food 1 / Purify 0, producer pull on.

## Install (coordinator, one build at a time)

`make verify` produces `dist/qol-craft-planet-crafter-try2-claude-<DisplayVersion>.zip`. Extract
it into `<game>/BepInEx/plugins/` so that `BepInEx/plugins/QolCraft/QolCraft.dll` exists. On
Unity 6 + BepInEx 5 set `HideManagerGameObject = true` in `BepInEx/config/BepInEx.cfg`.
`scripts/install.sh --yes` does both; it is deliberately **not** part of any make target and was
not run for this attempt. Remove with `scripts/install.sh --uninstall --yes` or delete the
`QolCraft` plugin folder.

## Build

```sh
mise trust && mise install   # dotnet SDK + shellcheck pins from mise.toml
make verify-and-fix          # after every edit: format + pure-logic tests (no game needed)
make verify                  # once before done: lint, tests, Release -warnaserror, zip + hygiene check
```

The plugin build needs the game and BepInEx 5 installed locally for compile-time references
(`PLANET_CRAFTER_PATH=<game folder>` if not in the default Steam location). See
[`docs/Development.md`](docs/Development.md).

## Layout

| Path | Holds |
|---|---|
| `src/QolCraft/Logic/` | Pure C#: planner, classifier, protocol codec, handshake, lock store. No engine imports. |
| `src/QolCraft/Engine/` | Thin BepInEx/Harmony/Unity/Netcode integration. |
| `tests/QolCraft.Tests/` | NUnit suite that links `Logic/` directly. Zero game DLLs. |
| `docs/` | `Testing.md` (honest status + live checklist), `Development.md`, `Research.md`. |
| `scripts/` | Packaging, zip hygiene check, coordinator install script. |
| `.agents/skills/planet-crafter-mod-development/` | Verified, build-stamped game quirks. |

## Decisions that differ from Attempt #1's field notes

- **Busy detection is count-based, not "any other watcher".** On this game build, display
  behaviours register a permanent inventory watch on every client, so the Attempt #1 rule would
  mark such containers busy forever. See the repo-local skill.
- **Locks are per save and flushed in the save hook** (Attempt #1 wrote a global file on click).
- **Guests flush their lock sidecar on a host `SaveNotice`**, since a guest never runs the save.
