# Research & licence notes

## Runtime audited (static inspection, read-only)

| Item | Value |
|---|---|
| Game | *The Planet Crafter*, Steam build id `27285103` |
| Engine | Unity `6000.3.27f2`, Mono, `Assembly-CSharp.dll` |
| Loader | BepInEx 5 (`win_x64`, HarmonyX) already present in the game folder |
| Networking | Unity Netcode for GameObjects (`Unity.Netcode.Runtime`) |
| Input | Unity Input System (`Unity.InputSystem`) |

Decompiled output was kept in a temporary directory outside this repository and is not
committed. Findings are summarised in original prose in
`.agents/skills/planet-crafter-mod-development/SKILL.md`.

## Vanilla QoL already present

The container screen has a native "transfer all" button and a modifier-click "transfer all of
this item". Logistics drones and auto-crafters automate at base scale and ignore walls, which is
why the default reach is a `20 m` sphere with line of sight off. There is no native quick-stack,
restock, item favouriting or per-container opt-out.

## References studied (behaviour and architecture only — no code or assets copied)

| Reference | Licence | Used for |
|---|---|---|
| `qol-craft` catalog, playbook, architecture and Attempt #1 field notes @ `0ef7ef00` | MIT | Feature scope, invariants, checklists. Prose and requirements only. |
| `akarnokd/ThePlanetCrafterMods` | Apache-2.0 | Listed in the `qol-craft` reference index as the ecosystem reference. **Not opened or read for this attempt.** |
| Terraria / Grounded / Core Keeper / Factorio (vanilla UX) | Proprietary games | Behavioural benchmarks via the `qol-craft` catalog. |
| `Goldenrevolver/QuickStackStore` (Valheim) | MIT | Named in the catalog as a deposit + restock + favouriting benchmark. Not read. |

Attempt #1's repository (`try1-gemini`) and sibling `try2-*` repositories were **not** read, per
the run's guardrails. All code here was written clean-room from the documents above and direct
inspection of the installed game.

## Third-party components shipped

None. The zip contains only `QolCraft.dll`, `version.txt` and `LICENSE.txt`.
