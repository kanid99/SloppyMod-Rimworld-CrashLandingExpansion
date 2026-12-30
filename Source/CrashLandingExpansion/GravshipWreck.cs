using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Gravship Down: the colony's gravship (Odyssey) has just been placed by the game's own gravship arrival; this
    /// turns it into a crash site. Parts are damaged or broken off (leaving rebuild blueprints), the hull is breached,
    /// fuel is spilled, fires start and the crew is hurt. The grav engine and pilot console survive, damaged, so the
    /// ship can be repaired and flown again.
    /// </summary>
    public static class GravshipWreck
    {
        public static void Wreck(Map map, int injury)
        {
            List<IntVec3> deck = new List<IntVec3>();
            foreach (IntVec3 c in map.AllCells)
            {
                TerrainDef t = c.GetTerrain(map);
                if (t != null && t.IsSubstructure)
                    deck.Add(c);
            }
            if (deck.Count == 0)
                return;

            HashSet<Building> buildings = new HashSet<Building>();
            foreach (IntVec3 c in deck)
            {
                List<Thing> things = c.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    Building b = things[i] as Building;
                    if (b != null && b.Faction == Faction.OfPlayer)
                        buildings.Add(b);
                }
            }

            // Off before the hull goes, so that none of it falls in on the crew.
            HullFittings.Unroof(map, deck);
            int broken = 0;
            foreach (Building b in new List<Building>(buildings))
            {
                if (b.Destroyed)
                    continue;
                string name = b.def.defName;
                bool vital = name == "GravEngine" || name == "PilotConsole";
                CompRefuelable fuel = b.GetComp<CompRefuelable>();
                if (fuel != null && fuel.Fuel > 0f)
                    fuel.ConsumeFuel(fuel.Fuel * Rand.Range(0.3f, 0.8f));
                if (!vital && b.def.useHitPoints && Rand.Chance(name == "GravshipHull" ? 0.15f : 0.12f))
                {
                    b.Destroy(DestroyMode.KillFinalize);   // leaves wreckage and a rebuild blueprint
                    broken++;
                    continue;
                }
                if (b.def.useHitPoints)
                {
                    float keep = vital ? Rand.Range(0.4f, 0.7f) : Rand.Range(0.2f, 0.9f);
                    b.HitPoints = Mathf.Max(1, Mathf.RoundToInt(b.MaxHitPoints * keep));
                }
            }

            int fires = Mathf.Clamp(deck.Count / 25, 4, 14);
            for (int i = 0; i < fires; i++)
                FireUtility.TryStartFireIn(deck.RandomElement(), map, Rand.Range(0.3f, 0.8f), null);

            HullFittings.Wire(map, deck, false, Faction.OfPlayer);
            HullFittings.Roof(map, deck);

            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            if (slag != null)
            {
                for (int i = 0; i < 6; i++)
                {
                    IntVec3 near = CellFinder.RandomClosewalkCellNear(deck.RandomElement(), map, 12);
                    GenPlace.TryPlaceThing(ThingMaker.MakeThing(slag), near, map, ThingPlaceMode.Near);
                }
            }

            if (Find.GameInitData != null || Find.TickManager.TicksGame < GenDate.TicksPerHour)
            {
                foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
                    Hurt(p, injury);
            }

            Find.LetterStack.ReceiveLetter("CLE_GravshipDownLabel".Translate(), "CLE_GravshipDownText".Translate(broken),
                LetterDefOf.ThreatBig, new TargetInfo(deck.RandomElement(), map));
        }

        /// <summary>Crash injuries like Crash Landing's: a spread of small hits, then a few harder ones.</summary>
        public static void Hurt(Pawn pawn, int maxDamage)
        {
            DamageDef[] kinds = { DamageDefOf.Blunt, DamageDefOf.Crush, DamageDefOf.Cut, DamageDefOf.Scratch };
            for (int i = 0; i < 4 && !pawn.Dead && !pawn.Downed; i++)
            {
                DamageInfo hit = new DamageInfo(kinds[Rand.Range(0, kinds.Length)], Rand.Range(1, 5), 1f);
                hit.SetBodyRegion(BodyPartHeight.Undefined, BodyPartDepth.Outside);
                pawn.TakeDamage(hit);
            }
            if (maxDamage <= 1)
                return;
            for (int i = 0; i < 2 && !pawn.Dead && !pawn.Downed; i++)
            {
                DamageInfo hit = new DamageInfo(kinds[Rand.Range(0, 3)], Rand.Range(1, maxDamage), 1f);
                hit.SetBodyRegion(BodyPartHeight.Undefined, BodyPartDepth.Outside);
                pawn.TakeDamage(hit);
            }
        }
    }
}
