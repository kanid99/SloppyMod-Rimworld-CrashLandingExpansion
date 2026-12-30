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
        public enum Kind { Slag, Burning, Volatile, Toxic, Shrapnel, Debris }

        static readonly string[] DebrisDefs = { "CLE_DebrisGirder", "CLE_DebrisHullChunk", "CLE_DebrisPlating", "CLE_DebrisMachinery", "CLE_DebrisSensor", "CLE_DebrisCore", "CLE_DebrisEngine" };
        static readonly float[] DebrisWeights = { 3f, 3f, 2f, 2f, 1.5f, 1f, 0.7f };

        /// <summary>
        /// A solid piece of wreckage that stays where it lands, somewhere open enough for all of it.
        /// </summary>
        static void DropDebris(Map map, List<Pawn> ours)
        {
            ThingDef faller = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_DebrisIncoming");
            if (faller == null)
                return;
            List<ThingDef> defs = new List<ThingDef>();
            List<float> weights = new List<float>();
            for (int i = 0; i < DebrisDefs.Length; i++)
            {
                ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(DebrisDefs[i]);
                if (d != null)
                {
                    defs.Add(d);
                    weights.Add(DebrisWeights[i]);
                }
            }
            if (defs.Count == 0)
                return;
            float total = 0f;
            foreach (float w in weights) total += w;
            float r = Rand.Value * total;
            ThingDef def = defs[defs.Count - 1];
            for (int i = 0; i < defs.Count; i++)
            {
                r -= weights[i];
                if (r <= 0f)
                {
                    def = defs[i];
                    break;
                }
            }
            Rot4 rot = def.rotatable ? Rot4.Random : Rot4.North;
            IntVec3 cell;
            if (!CellFinderLoose.TryGetRandomCellWith(delegate (IntVec3 c)
            {
                foreach (IntVec3 x in GenAdj.OccupiedRect(c, rot, def.size).ExpandedBy(1))
                {
                    if (!x.InBounds(map) || !x.Standable(map) || x.Roofed(map) || x.GetEdifice(map) != null || LaterCrash.Spared(map, x))
                        return false;
                }
                foreach (Pawn p in ours)
                    if (p.Position.InHorDistOf(c, 5f))
                        return false;
                return true;
            }, map, 300, out cell))
                return;
            Thing piece = ThingMaker.MakeThing(def);
            piece.HitPoints = Mathf.Max(1, Mathf.RoundToInt(piece.MaxHitPoints * Rand.Range(0.3f, 0.9f)));
            ScrapSkyfaller s = (ScrapSkyfaller)SkyfallerMaker.MakeSkyfaller(faller, piece);
            s.kind = Kind.Debris;
            s.debrisRot = rot;
            GenSpawn.Spawn(s, cell, map);
        }

        /// <summary>One to three pieces of scrap, somewhere open and not on top of anyone of yours.</summary>
        public static void Drop(Map map)
        {
            ThingDef faller = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_ScrapIncoming");
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            if (faller == null || slag == null)
                return;
            List<Pawn> ours = map.mapPawns.FreeColonistsSpawned;
            // Now and then a solid piece of the ship, the rest small scrap; after an asteroid strike, its rock too.
            if (Rand.Chance(0.45f))
                DropDebris(map, ours);
            if (CrashReasons.Current == CrashReason.Asteroid && Rand.Chance(0.3f))
                CrashReasons.DropRock(map, ours);
            int n = Rand.RangeInclusive(0, 2);
            for (int i = 0; i < n; i++)
                DropScrap(map, ours, faller, slag, PickKind());
        }

        /// <summary>After the crash is over: one small piece at a time, nothing that bursts or leaks.</summary>
        public static void DropStray(Map map)
        {
            ThingDef faller = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_ScrapIncoming");
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            if (faller == null || slag == null)
                return;
            List<Pawn> ours = map.mapPawns.FreeColonistsSpawned;
            if (Rand.Chance(0.35f))
                DropDebris(map, ours);
            else
                DropScrap(map, ours, faller, slag, Rand.Chance(0.25f) ? Kind.Burning : Kind.Slag);
        }

        static void DropScrap(Map map, List<Pawn> ours, ThingDef faller, ThingDef slag, Kind kind)
        {
            IntVec3 cell;
            if (!CellFinderLoose.TryGetRandomCellWith(delegate (IntVec3 c)
            {
                if (!c.Standable(map) || c.Roofed(map) || c.GetEdifice(map) != null || LaterCrash.Spared(map, c))
                    return false;
                foreach (Pawn p in ours)
                    if (p.Position.InHorDistOf(c, 4f))
                        return false;
                return true;
            }, map, 200, out cell))
                return;
            ScrapSkyfaller s = (ScrapSkyfaller)SkyfallerMaker.MakeSkyfaller(faller, ThingMaker.MakeThing(slag));
            s.kind = kind;
            GenSpawn.Spawn(s, cell, map);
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

    /// <summary>The burnt hull chunk wears the game's own ship chunk art, whatever its texture is called.</summary>
    [StaticConstructorOnStartup]
    public static class DebrisGraphics
    {
        static DebrisGraphics()
        {
            ThingDef chunk = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_DebrisHullChunk");
            ThingDef ship = ThingDefOf.ShipChunk;
            if (chunk == null || ship == null || ship.graphicData == null)
                return;
            GraphicData g = new GraphicData();
            g.CopyFrom(ship.graphicData);
            g.color = chunk.graphicData.color;
            g.drawSize = new Vector2(chunk.size.x, chunk.size.z);
            chunk.graphicData = g;
            chunk.graphic = g.Graphic;
            chunk.rotatable = false;
        }
    }

    public class ScrapSkyfaller : Skyfaller
    {
        public ScrapRain.Kind kind;
        public Rot4 debrisRot = Rot4.North;

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || hasImpacted)
                return;
            // A trail across the sky: smoke behind everything, sparks, and flame on what's burning.
            Vector3 at = DrawPos;
            bool hot = kind != ScrapRain.Kind.Slag && kind != ScrapRain.Kind.Toxic;
            if (Rand.Chance(kind == ScrapRain.Kind.Debris ? 0.7f : 0.45f))
                FleckMaker.ThrowSmoke(at, Map, kind == ScrapRain.Kind.Debris ? Rand.Range(1.2f, 2f) : Rand.Range(0.6f, 1.2f));
            if (hot && Rand.Chance(0.35f))
                FleckMaker.ThrowFireGlow(at, Map, kind == ScrapRain.Kind.Debris ? 1.5f : 0.8f);
            if (Rand.Chance(0.2f))
                FleckMaker.ThrowMicroSparks(at, Map);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref kind, "kind", ScrapRain.Kind.Slag);
            Scribe_Values.Look(ref debrisRot, "debrisRot", Rot4.North);
        }

        protected override void SpawnThings()
        {
            // A fuel cell or a bomb of a canister blows itself apart; the rest lands as slag.
            if (kind == ScrapRain.Kind.Volatile || kind == ScrapRain.Kind.Toxic)
            {
                innerContainer.ClearAndDestroyContents();
                return;
            }
            if (kind == ScrapRain.Kind.Debris)
            {
                // Lands turned as it fell; if something got there first, it comes to rest beside it.
                for (int i = innerContainer.Count - 1; i >= 0; i--)
                {
                    Thing t = innerContainer[i];
                    innerContainer.Remove(t);
                    if (GenSpawn.CanSpawnAt(t.def, Position, Map, debrisRot, true))
                        GenSpawn.Spawn(t, Position, Map, debrisRot, WipeMode.VanishOrMoveAside);
                    else
                        GenPlace.TryPlaceThing(t, Position, Map, ThingPlaceMode.Near, null, null, debrisRot);
                }
                return;
            }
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
                case ScrapRain.Kind.Debris:
                    FleckMaker.ThrowSmoke(c.ToVector3Shifted(), map, 2f);
                    if (Rand.Chance(0.35f))
                        FireUtility.TryStartFireIn(c, map, Rand.Range(0.3f, 0.7f), null);
                    break;
                case ScrapRain.Kind.Shrapnel:
                    GenExplosion.DoExplosion(c, map, Rand.Range(1.5f, 2.5f), DamageDefOf.Bomb, null);
                    break;
            }
        }
    }
}
