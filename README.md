# SloppyMods Crash Landing Expansion

An add-on for [Crash Landing](https://steamcommunity.com/sharedfiles/filedetails/?id=2289694750) (by GwinnBleidd
and Katavrik) for RimWorld 1.6 and 1.7. Load it after Crash Landing. It patches Crash Landing and never edits its
files.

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

## Building

    bash .github/release.sh --no-release

Licence: CC0.
