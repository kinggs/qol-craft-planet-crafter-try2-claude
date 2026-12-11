# AGENTS.md

Profile: code (BepInEx 5 game mod, C#)

Read this before working here. It applies to people and coding agents alike.

## What this repository is

Attempt #2 (`try2-claude`) of a Vanilla+ co-op-first QoL mod for *The Planet Crafter*, built from
the `qol-craft` knowledge base. Onboarding link, pinned:
`qol-craft` @ `0ef7ef00e8db212bd35176218c8355bb45f4f51d` →
`.agents/skills/qol-mod-engineering/SKILL.md`. Game-specific findings live in
[`.agents/skills/planet-crafter-mod-development/SKILL.md`](.agents/skills/planet-crafter-mod-development/SKILL.md).

## Front door

| Command | When | Proves |
|---|---|---|
| `make verify-and-fix` | After every edit | Formatting applied; pure-logic tests pass. Needs no game files. |
| `make verify` | Once, before "done" | Lint, tests, `Release -warnaserror` build, package, zip hygiene. |
| `make status` / `make help` | Any time | Read-only inspection. |

Neither gate proves in-game behaviour. Record what was actually exercised in `docs/Testing.md`.

## Invariants

1. **Pure logic stays pure.** Nothing under `src/QolCraft/Logic/` may reference Unity, BepInEx,
   Harmony, Netcode or `SpaceCraft`. The test project compiles those exact files with no game DLLs.
2. **No game files.** Never commit or package game or loader DLLs or decompiled source. Keep
   inspection output outside the repo. `make zip-check` enforces the package side.
3. **Tier 1 only.** No change to recipes, costs, timers, yields or the save format. Nothing is
   written into the game save; sidecars live under `BepInEx/config/QolCraft/`.
4. **Host authority.** Guests send intent only. The host resolves position from its own view of
   the sender, clamps every client-supplied value, and never sends a custom message to a client
   that has not said `Hello`.
5. **Unknown means excluded.** A container role that is not positively classified is `Excluded`.
6. **Never mutate a container open in another peer's UI.**
7. **Honest evidence.** Do not mark a live stage as passed from a build, a unit test or a
   headless boot.
8. **No personal paths, hostnames or identifiers** in committed files. Game location comes from
   `PLANET_CRAFTER_PATH` or `$HOME`.

## Parallel-run guardrail

While parallel evaluation runs share one Steam install: build and package only. Do not run
`scripts/install.sh`, edit Steam/BepInEx config, or launch the game.
