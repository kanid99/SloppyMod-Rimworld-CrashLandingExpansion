# Log, newest first. Each build's changes are in Changelog/.

## 2027-01-02
- 0.9.114: falling pieces crush whoever is under them. Before, only the skyfaller's small blast (30-40% of a bomb) did any harm.
## 2026-12-30
- 0.9.113: the scenario menu, as the owner decided.
- Set up this folder.
- 0.9.107 to 0.9.111, from the owner's play: the escape pod error, marines who left too soon, the marine shuttle, and what happens to downed marines.
- 0.9.104 to 0.9.106: Vanilla or DELUXE, fixes to the original, later crashes with their own story.
- 0.9.88 to 0.9.103: guards, uniforms, lockers, salvagers, their craft, convicts, roofs and wiring.
## 2026-12-28 to 12-29
- 17th-century people and technology; one threat per outbreak; marines.
## 2026-12-23 to 12-26
- Setup page and crash reasons; EMP burn-out; flight recorder; cargoes; the mad computer and its mystery; the lifeboat as a craft.
## 2026-12-17 to 12-20
- Rooms, layouts and casket art; Save Our Ship 2 wrecks; painted falling pieces; whole ships; lifeboats; falling scrap; Gravship Blueprints.
## 2026-12-12 to 12-16
- Started: reactor pollution, scenarios, the first modules, ship sections.

## Lessons
- A push from Claude's workspace doesn't start the release workflow: 0.9.107 to 0.9.113 reached `main` but never became releases. `claude/tools/ship.sh` now starts it and checks.
- The game kills many strangers the moment they're downed, by a hidden roll: set `pawn.health.overrideDeathOnDownedChance`.
- A stranger back on their feet may leave the map, so let them join at that moment and not when fully healed.
- Shuttle code asks for the class `Building_PassengerShuttle` and `CompShuttle`'s `shipDef`; landing uses the shuttle def's own size.
- Vanilla Gravship Expanded chapter 2's `CompEscapePod.CompPreventClaimingBy` fails on an empty pod; `OriginalFixes.cs` guards it.
- `CrashLanding_MTcounter` things are Crash Landing's invisible timers: never let them be claimed.
- Anything thrown by an XML field the game doesn't know only shows in the game's log: ask for `Player.log` after a test.
