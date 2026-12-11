# Testing

## Verification status

**Run:** `try2-claude` · **`qol-craft` pin:** `0ef7ef00e8db212bd35176218c8355bb45f4f51d` ·
**Date:** 2026-12-11 · **Game inspected:** Steam build `27285103`, Unity `6000.3.27f2`.
**Build under test:** the zip in `dist/`; its exact `DisplayVersion` is line 1 of the packaged
`QolCraft/version.txt` and is part of the zip filename.

**The current build has not been launched.** The parallel guardrail forbids this agent from
installing into the shared Steam folder or starting the game; live results below come from the
coordinator.

### Round 1 — coordinator live playtest of `0.2.0+b3.3e1f400` (save `QolTest-1`, game v2.208)

| Area | Result |
|---|---|
| Options → QoL-Craft tab | **Worked.** Rendered cleanly, `STATUS` showed the build, toggles, sliders and `DebugLogging` persisted. |
| HUD toasts | **Worked.** Fit the native toast box and were visible over the open Inventory. |
| Patches / performance | **Worked.** Zero Harmony errors; warm scan 0.050–0.065 ms. |
| Quick Deposit / restock (`G`) | **Failed — blocker.** `scan constructed=207 inReach=29 communal=0 producers=0`; `Container1` and `Container2` were classified `Excluded`. |

Cause: vanilla lockers carry `InventorySetFirstItemAsLinked` (their icon screen), and the
classifier excluded every `Inventory*` behaviour it did not list. Fixed in round 2 against a
table of every inventory-bearing prefab read from the installed game's asset data
(`tests/QolCraft.Tests/PrefabFixtures.cs`). `Vegetube2` and `VegetubeOutside1` are growers and
stay excluded on purpose.

### Round 2 — this build

Changes: classifier fix above; display stands now excluded; the classification debug line now
carries the reason and component names; default targets are Water 1 / Oxygen 1 / Food 1 /
Purify 0. **Not yet launched: the fix is proven against prefab data and unit tests only.**
An existing `qolcraft.planetcrafter.cfg` keeps the old targets of 2 — delete it (or run
`scripts/install.sh --yes --fresh`) to get the new defaults.

| Level | Status | What it proves | What it does not prove |
|---|---|---|---|
| Pure-logic tests (`make test`, 103 NUnit tests, zero game DLLs) | **Passed** | Planner rules, conservation, quality order, role classification, private-tag matching, UI allowlist, lock staging/rollback, protocol framing and bounds, handshake, request/replay state machines, scripted two-guest races | Anything involving the engine |
| `Release -warnaserror` build | **Passed** | Every game, Unity, Netcode, Harmony and BepInEx signature the mod references exists in the inspected build | Runtime loading, patch attachment |
| Static inspection | **Done** | Patch targets and private members exist with the names and parameters used (listed in the repo-local skill) | That they behave as read at runtime |
| Zip hygiene (`make zip-check`) | **Passed** | POSIX entry paths, only `QolCraft.dll` + `version.txt` + `LICENSE.txt`, run label and `DisplayVersion` stamped | Installability in a real game folder |
| Headless boot | **Not run** | — | — |
| Stage A — boot, Options UI, telemetry | **Passed in round 1** on `0.2.0+b3.3e1f400` (coordinator); re-check on this build | Tab, STATUS, persistence, toasts, no patch errors | — |
| Stage B — solo functional script | **Failed in round 1** (lockers excluded); **pending re-test** on this build | — | — |
| Stage C — vanilla save safety | **Pending coordinator testing** | — | — |
| Stage D — live co-op matrix | **Pending coordinator testing** | — | — |

No contention-safety claim is made. The scripted race tests exercise the production planner,
codec and replay cache against an in-test inventory model; they are not a live three-player race.

## Highest-risk areas for the first live launch

Ordered by how likely they are to need a fix, so the coordinator knows where to look first.

1. **Options → QoL-Craft tab layout.** *(Round 1: rendered cleanly — resolved.)* The tab is cloned at runtime from whichever Options tab
   contains a `ScrollRect` (preferring one named `…Game…`), and rows are cloned from the first
   real toggle and slider found. The prefab hierarchy could not be inspected statically, so
   spacing, label placement and the header text size are guesses. If cloning fails the log says
   so in one line and the mod still works from its `.cfg`.
2. **Toast placement.** *(Round 1: visible over the open Inventory — resolved.)* Summaries use the game's side-notification list
   (`InformationsDisplayer`). Whether it is visible while the Inventory or Container screen is
   open is unknown.
3. **Lock badge art.** The badge reuses the sprite from the slot's native lock image, tinted
   gold. If that object carries no sprite the badge is a plain gold square.
4. **Container classification.** Now pinned to the real prefab table, but the placed object may
   carry components the prefab does not. With `DebugLogging` on, each prefab type logs once:
   `classified Container1 as CommunalStorage (plain storage) playerBuilt=True
   opensAsContainer=True components=[…]`. Expect `communal` and `producers` above 0 in the
   `scan` line near lockers and a water collector.
5. **Busy detection baseline.** Count-based (see the skill). Needs Stage D to confirm.

## Live checklist (qol-craft `playbook/live-testing-guide.md`)

Step 0 first: back up the real save, clone a test save and change its `saveDisplayName`, confirm
`HideManagerGameObject = true`, and remove any other candidate's plugin folder, `.cfg` and lock
sidecars. Record pass/fail and the log lines below.

### Stage A — boot, Options, telemetry

- [ ] Log banner: `QoL-Craft <DisplayVersion> (try2-claude) | game … | key G | policy: …`
- [ ] No `Patch … failed to attach`, no `DEGRADED`, no per-frame spam
- [ ] Log line `Options → QoL-Craft tab attached (toggle row ok, slider row ok)`
- [ ] Tab uses native controls; `STATUS` header shows the installed `DisplayVersion` and
      `Solo / Host (authoritative)`
- [ ] Checkboxes are real toggles; sliders move handle and number together; list scrolls
- [ ] A changed setting survives reopening Options and changes behaviour

### Stage B — solo

- [ ] B1 `G` in world, on Inventory (`Tab`), and with a container open: deposits and the open
      grid refreshes. Blocked in Chat, a rename box, Pause and Options.
- [ ] B2 10 Iron with 7 free slots → `Deposited 7: Iron x7 (full: Iron x3)`
- [ ] B3 `[private]`, `Private`, `Iron (private)` lockers skipped for deposit and restock;
      `Deprived` not skipped
- [ ] B4 Reaches lockers around a corner at 20 m; with `DebugLogging` the `[host] QuickDeposit …
      ms` line stays well under 2 ms warm
- [ ] B5 Empty Water near a water collector / auto-crafter → pulled, producer before an
      equal-quality locker; extra water is never pushed into a producer; growers, converters and
      shredders untouched
- [ ] B6 Mixed-tier food: highest restore value pulled first; above target, lowest tier deposits
      first
- [ ] B7 `Alt+Click`: gold border + badge at once and after reopening the inventory; locked item
      stays while its sibling deposits; unlock then deposit works; a locked Water counts toward
      the target; **save + reload keeps the lock; quit without saving rolls it back**
- [ ] B8 Out of range of an essential → `low stock: <Category> x<N>`, nothing for Purify at
      target 0; full backpack deposits first then restocks, or reports `backpack full for restock`

### Stage C — vanilla save safety

- [ ] With `DOORSTOP_DISABLE=1` (or the plugin folder removed) the test save loads with zero
      errors and identical item counts

### Stage D — co-op

- [ ] Modded host + modded guest: guest log `Hello sent` → `HelloAck: synced`; host log `Hello
      from client … -> HelloAck`; guest `STATUS` shows `synced, host build matches`; guest
      deposit, restock, producer pull and locks execute on the host and refresh the guest UI
- [ ] Modded host + vanilla guest: no unknown-message errors or disconnects; the vanilla guest
      sees container changes
- [ ] Vanilla host + modded guest: one toast `Quick Deposit requires the host to have QoL-Craft`;
      nothing changes locally
- [ ] Host holds a matching locker open while the guest presses `G` → skipped, reported `busy`
- [ ] Close / immediate reopen and save / reload: contents agree on every peer
- [ ] Host + two guests race for the last slot and the last unit; totals conserved on all three;
      disconnect and reconnect leaves clean state

## Known limitations (by design or untested)

- A guest on a vanilla host can stage locks, but they are never written because no save notice
  arrives; they last for the session only.
- Replay protection is per host session: the recorded outcomes are dropped when the host leaves
  the world.
- Restock never swaps a lower-quality carried item for a better one in storage; it only fills
  shortfalls.
- Only a container's primary inventory is considered; secondary inventories are ignored.
