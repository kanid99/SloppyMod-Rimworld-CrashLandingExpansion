# SloppyMods Crash Landing Expansion

An add-on for [Crash Landing](https://steamcommunity.com/sharedfiles/filedetails/?id=2289694750) (by GwinnBleidd
and Katavrik) for RimWorld 1.6 and 1.7. Load it after Crash Landing. It patches Crash Landing and never edits its
files.

Scenarios (each one is a single "crash landing" scenario part, editable in the scenario editor):

- **Crash Landing: Easy / Hard / Custom** (Easy and Hard replace Crash Landing's own).
- **Lone Survivor**, **Colony Ship**, **Shot Down** (a follow-up attack on the wreck) and **Gravship Down**
  (Odyssey: your gravship lands wrecked, using the game's own gravship start).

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

## Ship modules

`Defs/ModuleCrashes.xml` defines crash parts that land as structures. Each is an IncidentDef run by
`IncidentWorker_ModuleCrash`, with a `ModuleCrashExtension` naming the falling skyfaller, the PrefabDef it
lands as (Odyssey only; otherwise a pile of wreckage) and its contents (`ModuleContentsMaker`). The defNames
end in `CrashIncident`, so the Custom scenario lists them, and `Patches/ModuleCrashes.xml` adds them to Crash
Landing's own crash templates when the mods they need are active.

## Art

`python3 Source/Art/casket_art.py` (cairocffi and Pillow) draws the wrecked caskets' damage overlays in
`Textures/Things/Building/`. Change the drawing there and re-run; don't edit the PNGs by hand.

The wrecked caskets are drawn from the game's own textures (vanilla's ship cryptosleep casket, Save Our
Ship 2's sleep pod) by path, never copied into this mod: `Building_Wreck` prints the overlay on top. That
keeps everything shipped here our own art and CC0.

## Building

    bash .github/release.sh --no-release

Licence: CC0.
