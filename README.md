# SloppyMods Crash Landing Expansion

An add-on for [Crash Landing](https://steamcommunity.com/sharedfiles/filedetails/?id=2289694750) (by GwinnBleidd
and Katavrik) for RimWorld 1.6 and 1.7. Load it after Crash Landing. It patches Crash Landing and never edits its
files.

Ideas, their status, the rules agreed so far and progress: [claude/](claude/README.md).

## Vanilla or Deluxe

The mod options choose what this runs as (`ModMode.cs`; read while loading, so it takes a restart):

- **Vanilla Crash Landing**: the original, with its faults fixed. Its own scenarios and parts, nothing of ours.
- **Crash Landing DELUXE** (default): the fixes and everything else in this repository.

XML patches that belong to one of them are wrapped in `CrashLandingExpansion.PatchOperationWhen` (`<when>Deluxe</when>`,
with `match` and `nomatch`). `<when>Pollution</when>` follows the separate option that replaces the reactor's radiation.
Our defs load either way, so a Deluxe save still opens in Vanilla.

Fixes to the original, in both (`OriginalFixes.cs` unless noted):

- bullets fired without a shooter hit again (`CrashLandingExpansion.cs`)
- parts no longer fall into a mountain corner when the middle of the map is all rock (`CrashSequenceTargeting.cs`)
- its invisible timers can't be claimed (`Patches/CrashLandingExpansion.xml`)
- the delay between parts, people per block and "fill the block" settings apply without a restart
- "your tribals know nothing" no longer strips the starting research of every later tribal game in the session
- no random ship crashes on maps in space
- no error when the game has no faction of the sort a wreck's people need
- escaped prisoners are called prisoners, not pirates
- no error when the shot that destroys an engine also sets off its fuel
- something destroyed during a radiation pulse no longer makes the reactor pulse again at once
- the radiation shielding line in the reactor's inspect pane has a line of its own

## Deluxe

Scenarios (each one is a single "crash landing" scenario part, editable in the scenario editor):

- **Escape Pods** (essentially Crash Landing Classic; its defName is still `CLE_CrashLanding_Easy`), **Lone Survivor** and **Ship Crash**: choose the
  ship, why it came down and its passengers on the setup page (`ShipSetupPage.cs`, `setupPage`) before choosing colonists.
- **Shot Down** (a battle and a follow-up attack on the wreck; the setup page asks for the attacker instead) and **Gravship Down** (Odyssey: your gravship lands
  wrecked, using the game's own gravship start).
- The original's Easy and Hard are removed; its Tribal Slaves stays.

With Biotech:

- A crashed ship reactor leaks toxic gas around itself (further when it holds more fuel) and slowly pollutes the
  ground, using the game's own pollution and toxic gas, instead of Crash Landing's radiation. Gas masks, tox
  resistance and genes protect as usual; clear the ground with the normal clear-pollution area; deconstruct the
  reactor to stop it.
- Crash Landing's radiation sickness, radioactive wasteland, "fix radiation shielding" job and wasteland cleanup
  order are removed. Wasteland already on a map turns back into its original ground, polluted.

Always:

- Removes Crash Landing's patch that made every bullet fired without a shooter (traps, events, other mods) do
  nothing on impact. Crash Landing's own crash debris never relied on it.

Without Biotech, the reactor keeps Crash Landing's original radiation.

## Later crashes

Crash Landing's random ship crash is replaced in Deluxe by `LaterCrash.cs`: a `ScenPart_CrashLanding` made on the spot
plans the ship (`FallLater`) and stays in `GameComponent_ShipWreck.later`, so everything that reads the scenario's
settings (`ScenPart_CrashLanding.Current`) reads that ship's instead. A third of them are battles: both ships fall, only
the one attacked, or only the attacker. Pieces keep clear of the settlement (`LaterCrash.Spared`) except for a small
chance in the mod options. Their survivors belong to `CLE_Survivors`, a neutral hidden faction, and decide for
themselves (`Survivors.cs`).

## Ship modules

`Defs/ModuleCrashes.xml` defines crash parts that land as structures. Each is an IncidentDef run by
`IncidentWorker_ModuleCrash`, with a `ModuleCrashExtension` naming the falling skyfaller, the PrefabDef it
lands as (Odyssey only; otherwise a pile of wreckage) and its contents (`ModuleContentsMaker`). The defNames
end in `CrashIncident`, so the scenario editor lists them, and `Patches/ModuleCrashes.xml` adds them to Crash
Landing's own crash templates when the mods they need are active.

After a module's PrefabDef is spawned, `HullShaper` reshapes its box of hull into a piece of a ship:
bevelled corners, side pods, a tapered nose, a connector stub torn open at the end, wing struts. Each change
is checked cell by cell and skipped if it doesn't fit; in a ship section only the module's outer side changes.

## Art

`python3 Source/Art/import_caskets.py` (Pillow, numpy) turns the painted wrecked-casket images in
`Source/Art/source/` into game textures (cut out, scaled to 128x256, all four facings). Those textures
are not CC0: see LICENSE-ART.md.

The falling ship (`Textures/Things/Skyfaller/`) is painted with Gemini (`Source/Art/source/FallingShip_gemini.png`
and the four-piece sheet `FallingModules_gemini.png`): `python3 Source/Art/import_falling.py` cuts them out. Modules
fall as the piece that matches them (bridge, habitation, engine, cargo); sections and Colony Ship's hull as the
whole ship. `Source/Art/falling_hull.py` draws the glow round them.

## Building

    bash .github/release.sh --no-release

Licence: CC0.
