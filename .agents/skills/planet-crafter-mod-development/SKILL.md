---
name: planet-crafter-mod-development
description: "Verified, non-obvious engine facts for building this QoL-Craft mod against The Planet Crafter (Unity 6, BepInEx 5, Netcode for GameObjects). Use before changing anything under src/QolCraft/Engine or re-inspecting the game after an update."
---

# Planet Crafter mod development (repo-local)

Cross-game method lives in the shared `qol-mod-engineering` skill (pinned in `AGENTS.md`). This
file records only what was learned about this game. **Evidence level for everything below: static
inspection of Steam build `27285103` (Unity `6000.3.27f2`). Nothing here has been observed
running.** Re-check each item when the build id changes; `Engine/GameAccess.cs` logs which
private member went missing.

## Authority and replication

- Every inventory, including each guest's backpack, lives on the host in
  `InventoriesHandler`. Solo play is also a Netcode host, so one code path serves solo and host.
- The vanilla transfer RPC adds to the destination first and removes from the source only when
  the add succeeded, then calls `PropagateModification` on both. `Engine/QuickDepositService.cs`
  mirrors that order.
- `DirtyInventory(id, client, ignoreEditingClient)` only reaches clients **watching** that
  inventory. Each player permanently watches their own backpack, so a host-side change to a
  guest's backpack reaches that guest through the native snapshot.
- Planet switching is session-wide, so the host's current planet hash is the right filter for
  every player. Placed objects on other planets keep inactive GameObjects on the host.

## Busy containers: do not use "any other watcher"

Display behaviours such as `InventoryShowContent`, `InventoryChangeMaterial` and
`InventoryHideIfFull` call `BeginInventoryWatch` once per client and never stop. A container
carrying one therefore always has a watcher from every peer. Opening the container UI adds one
more watch for that client. `Logic/WatcherRules.cs` treats the host's own count (minus its own
open UI) as the baseline and calls a container busy only when another peer exceeds it.

## Container roles

Classification reads component type names from the placed object and is cached per group hash.
The primary inventory of a generator or auto-crafter is its output. Growers keep the seed in the
primary inventory; converters hold recipe inputs; the destructor empties itself when full. The
allow/deny lists are in `Logic/ContainerClassifier.cs`; anything unrecognised is `Excluded`.

Container text labels are mirrored onto the host's `WorldObject` text, so the private tag can be
read without touching a GameObject.

## UI traps

- Native option controls bind themselves in `OnEnable` (types in the `GameOptionsUtility`
  namespace). Clone Options rows under an **inactive** parent and remove those components before
  activating, or the clone will write the vanilla setting it was copied from.
- Cloned buttons, toggles and sliders keep serialized listeners. Replace the whole event object
  rather than calling `RemoveAllListeners`, which leaves persistent calls in place.
- A dropdown contains a hidden template `Toggle`; skip any toggle with a dropdown ancestor.
- The Options window lowers `Time.timeScale`; use unscaled time for anything live in that tab.
- Inventory slots are configured while inactive and `Start()` runs afterwards, resetting native
  lock visuals. Custom slot overlays are a separate child synced from both `SetDisplay` and
  `Start`.
- The item click handler receives the pointer event, so a modifier-click can be intercepted in a
  prefix. The game's own modifier ("transfer all of this item") is an Input System action, not
  Alt.

## Saving

World saves are written by one static export call that receives the save file name; the lock
sidecar is flushed in a postfix on it. Guests never run it, hence the `SaveNotice` message.

## Networking

`CustomMessagingManager` is recreated per session, so the named-message handler is re-registered
whenever the instance changes. Unregistered named messages are dropped without an error.
