using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// While the ship is coming down, the sky keeps raining its scrap: worthless, but it burns, bursts, and leaks
    /// poison. Driven by <see cref="GameComponent_ShipWreck"/> for as long as slices are still to fall, and a while after.
    /// </summary>
    public static class ScrapRain
    {
        public enum Kind { Slag, Burning, Volatile, Toxic, Shrapnel }

        /// <summary>One to three pieces of scrap, somewhere open and not on top of anyone of yours.</summary>
        public static void Drop(Map map)
        {
            ThingDef faller = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_ScrapIncoming");
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            if (faller == null || slag == null)
                return;
            List<Pawn> ours = map.mapPawns.FreeColonistsSpawned;
            int n = Rand.RangeInclusive(1, 3);
            for (int i = 0; i < n; i++)
            {
                IntVec3 cell;
                if (!CellFinderLoose.TryGetRandomCellWith(delegate (IntVec3 c)
                {
                    if (!c.Standable(map) || c.Roofed(map) || c.GetEdifice(map) != null)
                        return false;
                    foreach (Pawn p in ours)
                        if (p.Position.InHorDistOf(c, 4f))
                            return false;
                    return true;
                }, map, 200, out cell))
                    continue;
                ScrapSkyfaller s = (ScrapSkyfaller)SkyfallerMaker.MakeSkyfaller(faller, ThingMaker.MakeThing(slag));
                s.kind = PickKind();
                GenSpawn.Spawn(s, cell, map);
            }
        }

        static Kind PickKind()
        {
            float r = Rand.Value;
            if (r < 0.35f) return Kind.Slag;
            if (r < 0.6f) return Kind.Burning;
            if (r < 0.78f) return Kind.Volatile;
            if (r < 0.92f) return ModsConfig.BiotechActive ? Kind.Toxic : Kind.Burning;
            return Kind.Shrapnel;
        }
    }

    public class ScrapSkyfaller : Skyfaller
    {
        public ScrapRain.Kind kind;

        protected override void Tick()
        {
            base.Tick();
            if (Spawned && !hasImpacted && kind != ScrapRain.Kind.Slag && Rand.Chance(0.4f))
                FleckMaker.ThrowSmoke(DrawPos, Map, Rand.Range(0.6f, 1.2f));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref kind, "kind", ScrapRain.Kind.Slag);
        }

        protected override void SpawnThings()
        {
            // A fuel cell or a bomb of a canister blows itself apart; the rest lands as slag.
            if (kind == ScrapRain.Kind.Volatile || kind == ScrapRain.Kind.Toxic)
                innerContainer.ClearAndDestroyContents();
            else
                base.SpawnThings();
        }

        protected override void Impact()
        {
            Map map = Map;
            IntVec3 c = Position;
            base.Impact();
            if (map == null)
                return;
            switch (kind)
            {
                case ScrapRain.Kind.Slag:
                    if (Rand.Chance(0.25f))
                        FireUtility.TryStartFireIn(c, map, Rand.Range(0.2f, 0.5f), null);
                    break;
                case ScrapRain.Kind.Burning:
                    foreach (IntVec3 x in GenRadial.RadialCellsAround(c, 1.9f, true))
                        if (x.InBounds(map) && Rand.Chance(0.55f))
                            FireUtility.TryStartFireIn(x, map, Rand.Range(0.3f, 0.8f), null);
                    break;
                case ScrapRain.Kind.Volatile:
                    GenExplosion.DoExplosion(c, map, Rand.Range(1.9f, 3.4f), DamageDefOf.Flame, null);
                    break;
                case ScrapRain.Kind.Toxic:
                    PollutionUtility.GrowPollutionAt(c, map, Rand.RangeInclusive(6, 16));
                    GasUtility.AddGas(c, map, GasType.ToxGas, Rand.Range(2.5f, 4f));
                    break;
                case ScrapRain.Kind.Shrapnel:
                    GenExplosion.DoExplosion(c, map, Rand.Range(1.5f, 2.5f), DamageDefOf.Bomb, null);
                    break;
            }
        }
    }
}
