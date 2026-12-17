using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// How a landed module looks. With Save Our Ship 2 active, its wreck parts replace the gravship ones: wrecked
    /// hull for gravship hull, damaged airlocks for doors, hull wreckage plating over the deck, and its own
    /// cryptosleep caskets. Those are the parts Save Our Ship 2 itself builds its wrecks from, so the module
    /// salvages like one of its wrecks and never counts as a flyable ship. Then every module gets dressed as a
    /// crash site: rubble, ash, scattered machine parts and scorch marks.
    /// </summary>
    public static class ShipStyle
    {
        public const string SaveOurShip = "kentington.saveourship2";

        static readonly Dictionary<string, string> SosSwap = new Dictionary<string, string>
        {
            { "GravshipHull", "Ship_Beam_Wrecked" },
            { "Door", "ShipAirlockWrecked" },
            { "CryptosleepCasket", "Ship_CryptosleepCasket" },
        };

        public static bool SosActive
        {
            get { return ModsConfig.IsActive(SaveOurShip) && DefDatabase<ThingDef>.GetNamedSilentFail("Ship_Beam_Wrecked") != null; }
        }

        /// <summary>Swaps gravship parts for Save Our Ship 2's wreck parts, in place. Returns the new list.</summary>
        public static List<Thing> Restyle(List<Thing> spawned, Map map)
        {
            if (!SosActive)
                return spawned;
            List<Thing> result = new List<Thing>();
            foreach (Thing t in spawned)
            {
                string name;
                ThingDef swap = !t.Destroyed && SosSwap.TryGetValue(t.def.defName, out name) ? DefDatabase<ThingDef>.GetNamedSilentFail(name) : null;
                // Now and then a stretch of hull carries a vent, as Save Our Ship 2's hulls do.
                if (swap != null && t.def.defName == "GravshipHull" && Rand.Chance(0.08f))
                    swap = DefDatabase<ThingDef>.GetNamedSilentFail("ShipInside_PassiveVent") ?? swap;
                if (swap == null)
                {
                    result.Add(t);
                    continue;
                }
                IntVec3 at = t.Position;
                Rot4 rot = t.Rotation;
                Faction faction = t.Faction;
                t.Destroy(DestroyMode.Vanish);
                Thing n = ThingMaker.MakeThing(swap, swap.MadeFromStuff ? GenStuff.DefaultStuffFor(swap) : null);
                if (faction != null && n.def.CanHaveFaction)
                    n.SetFaction(faction);
                result.Add(GenSpawn.Spawn(n, at, map, swap.rotatable ? rot : Rot4.North));
            }
            return result;
        }

        /// <summary>Save Our Ship 2's hull wreckage over the deck, wherever it fits without displacing anything.</summary>
        public static void Plate(List<IntVec3> deck, Map map)
        {
            if (!SosActive)
                return;
            ThingDef plate = DefDatabase<ThingDef>.GetNamedSilentFail("ShipHullTileWrecked");
            if (plate == null)
                return;
            foreach (IntVec3 c in deck)
            {
                if (!c.InBounds(map) || Rand.Chance(0.08f))
                    continue;   // a few torn-away plates show the deck beneath
                bool clear = true;
                List<Thing> things = c.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i].def == plate || GenSpawn.SpawningWipes(plate, things[i].def))
                    {
                        clear = false;
                        break;
                    }
                }
                if (!clear)
                    continue;
                Thing p = ThingMaker.MakeThing(plate);
                p.HitPoints = Mathf.Max(1, Mathf.RoundToInt(p.MaxHitPoints * Rand.Range(0.3f, 1f)));
                GenSpawn.Spawn(p, c, map);
            }
        }

        /// <summary>The look of a crash: rubble, ash and machine bits on the deck, worst near the walls.</summary>
        public static void Dress(List<IntVec3> deck, Map map)
        {
            if (deck.Count == 0)
                return;
            ThingDef rubble = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_RubbleBuilding");
            ThingDef ash = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_Ash");
            ThingDef bits = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_MachineBits");
            int n = Mathf.Max(4, deck.Count / 5);
            for (int i = 0; i < n; i++)
            {
                IntVec3 c = deck.RandomElement();
                if (!c.InBounds(map) || !c.Standable(map))
                    continue;
                float r = Rand.Value;
                ThingDef def = r < 0.45f ? rubble : (r < 0.8f ? ash : bits);
                if (def != null)
                    FilthMaker.TryMakeFilth(c, map, def, Rand.RangeInclusive(1, 3));
            }
            // Debris blown out around the hull.
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            CellRect bounds = CellRect.FromLimits(deck[0], deck[0]);
            foreach (IntVec3 c in deck)
                bounds = bounds.Encapsulate(c);
            CellRect around = bounds.ExpandedBy(3).ClipInsideMap(map);
            for (int i = 0; i < Rand.RangeInclusive(2, 5); i++)
            {
                IntVec3 c = around.RandomCell;
                if (bounds.Contains(c) || !c.Standable(map))
                    continue;
                if (rubble != null)
                    FilthMaker.TryMakeFilth(c, map, rubble, 2);
                if (slag != null && Rand.Chance(0.5f))
                    GenPlace.TryPlaceThing(ThingMaker.MakeThing(slag), c, map, ThingPlaceMode.Near);
            }
        }
    }
}
