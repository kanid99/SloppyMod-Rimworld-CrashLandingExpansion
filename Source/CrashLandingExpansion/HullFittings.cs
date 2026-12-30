using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// What every piece of the ship has whatever it was for: wiring under the deck, from its batteries and generators
    /// to everything that runs on power, and a roof, as much of it as came through the crash.
    /// </summary>
    public static class HullFittings
    {
        public static bool OnDeck(Map map, IntVec3 c)
        {
            if (!c.InBounds(map))
                return false;
            if (SectionHull.IsDeck(map, c))
                return true;
            TerrainDef under = map.terrainGrid.FoundationAt(c);
            return under != null && under.IsSubstructure;
        }

        public static List<IntVec3> Deck(Map map, CellRect area)
        {
            List<IntVec3> deck = new List<IntVec3>();
            foreach (IntVec3 c in area.ClipInsideMap(map))
                if (OnDeck(map, c))
                    deck.Add(c);
            return deck;
        }

        // ---- Wiring ----

        static bool Transmits(Map map, IntVec3 c)
        {
            List<Thing> things = c.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
                if (things[i].def.category == ThingCategory.Building && things[i].def.EverTransmitsPower)
                    return true;
            return false;
        }

        /// <summary>Takes a cell into the net, with everything that already carries power on from there.</summary>
        static void Join(Map map, HashSet<IntVec3> cells, HashSet<IntVec3> net, IntVec3 from)
        {
            Queue<IntVec3> open = new Queue<IntVec3>();
            if (net.Add(from))
                open.Enqueue(from);
            while (open.Count > 0)
            {
                IntVec3 c = open.Dequeue();
                if (!Transmits(map, c))
                    continue;
                for (int i = 0; i < 4; i++)
                {
                    IntVec3 n = c + GenAdj.CardinalDirections[i];
                    if (cells.Contains(n) && !net.Contains(n) && Transmits(map, n))
                    {
                        net.Add(n);
                        open.Enqueue(n);
                    }
                }
            }
        }

        /// <summary>
        /// Hidden conduit from one thing to the next nearest, until everything on this stretch of deck that makes,
        /// stores or uses power is on one circuit. Pieces that landed apart stay apart.
        /// </summary>
        /// <param name="sure">The cells are known to be the ship's, whatever its deck is made of.</param>
        public static void Wire(Map map, List<IntVec3> deck, bool sure = false, Faction owner = null)
        {
            ThingDef conduit = ThingDefOf.HiddenConduit;
            if (conduit == null || deck.Count == 0)
                return;
            HashSet<IntVec3> cells = new HashSet<IntVec3>();
            foreach (IntVec3 c in deck)
                if (sure ? c.InBounds(map) : OnDeck(map, c))
                    cells.Add(c);
            List<Thing> ends = new List<Thing>();
            Dictionary<IntVec3, List<Thing>> at = new Dictionary<IntVec3, List<Thing>>();
            HashSet<Thing> seen = new HashSet<Thing>();
            foreach (IntVec3 c in deck)
            {
                if (!cells.Contains(c))
                    continue;
                foreach (Thing t in c.GetThingList(map))
                {
                    Building b = t as Building;
                    if (b == null || !seen.Add(b) || b.TryGetComp<CompPower>() == null || (b.def.building != null && b.def.building.isPowerConduit))
                        continue;
                    ends.Add(b);
                    foreach (IntVec3 x in b.OccupiedRect())
                    {
                        List<Thing> here;
                        if (!at.TryGetValue(x, out here))
                            at[x] = here = new List<Thing>();
                        here.Add(b);
                    }
                }
            }
            if (ends.Count < 2)
                return;
            // Start from what holds or makes power.
            ends.SortByDescending(delegate (Thing t) { return t.def.EverTransmitsPower ? 1 : 0; });
            HashSet<Thing> left = new HashSet<Thing>(ends);
            HashSet<IntVec3> net = new HashSet<IntVec3>();
            foreach (Thing first in ends)
            {
                if (!left.Contains(first))
                    continue;
                net.Clear();
                IntVec3 start = IntVec3.Invalid;
                foreach (IntVec3 x in first.OccupiedRect())
                    if (cells.Contains(x))
                    {
                        start = x;
                        break;
                    }
                left.Remove(first);
                if (!start.IsValid)
                    continue;
                Join(map, cells, net, start);
                while (left.Count > 0)
                {
                    foreach (IntVec3 c in net)
                    {
                        List<Thing> here;
                        if (at.TryGetValue(c, out here))
                            foreach (Thing t in here)
                                left.Remove(t);
                    }
                    Dictionary<IntVec3, IntVec3> cameFrom = new Dictionary<IntVec3, IntVec3>();
                    Queue<IntVec3> open = new Queue<IntVec3>();
                    foreach (IntVec3 c in net)
                    {
                        cameFrom[c] = c;
                        open.Enqueue(c);
                    }
                    IntVec3 found = IntVec3.Invalid;
                    while (open.Count > 0 && !found.IsValid)
                    {
                        IntVec3 c = open.Dequeue();
                        for (int i = 0; i < 4; i++)
                        {
                            IntVec3 n = c + GenAdj.CardinalDirections[i];
                            if (!cells.Contains(n) || cameFrom.ContainsKey(n))
                                continue;
                            cameFrom[n] = c;
                            open.Enqueue(n);
                            List<Thing> here;
                            if (at.TryGetValue(n, out here) && here.Exists(delegate (Thing t) { return left.Contains(t); }))
                            {
                                found = n;
                                break;
                            }
                        }
                    }
                    if (!found.IsValid)
                        break;
                    List<IntVec3> path = new List<IntVec3>();
                    for (IntVec3 c = found; ; c = cameFrom[c])
                    {
                        path.Add(c);
                        if (cameFrom[c] == c)
                            break;
                    }
                    foreach (IntVec3 c in path)
                        Lay(map, conduit, c, owner);
                    foreach (IntVec3 c in path)
                    {
                        net.Remove(c);
                        Join(map, cells, net, c);
                    }
                }
            }
        }

        static void Lay(Map map, ThingDef conduit, IntVec3 c, Faction owner)
        {
            if (Transmits(map, c))
                return;
            Thing wire = ThingMaker.MakeThing(conduit);
            if (owner != null)
                wire.SetFaction(owner);
            GenSpawn.Spawn(wire, c, map, Rot4.North, WipeMode.VanishOrMoveAside);
        }

        // ---- Roof ----

        /// <summary>Things that can't work or take off with a roof over them.</summary>
        static bool NeedsSky(Thing t)
        {
            ThingDef d = t.def;
            if (d.category != ThingCategory.Building && d.category != ThingCategory.Pawn)
                return false;
            if (d.defName.Contains("Shuttle") || d.defName.Contains("Thruster") || d.thingClass.Name.Contains("Vehicle"))
                return true;
            if (d.comps != null)
                foreach (CompProperties p in d.comps)
                    if (p is CompProperties_Launchable)
                        return true;
            if (d.PlaceWorkers != null)
                foreach (PlaceWorker w in d.PlaceWorkers)
                    if (w is PlaceWorker_NotUnderRoof)
                        return true;
            return false;
        }

        /// <summary>
        /// Roofs a piece that has just landed. No two come out alike: some nearly whole, some half gone, holed at
        /// random, open wherever the hull is breached and burnt through above fires. Call when nothing more of its
        /// hull will be taken away, or what it held up falls in on the people below.
        /// </summary>
        public static void Roof(Map map, List<IntVec3> deck, bool sure = false)
        {
            HashSet<IntVec3> whole = new HashSet<IntVec3>();
            foreach (IntVec3 c in deck)
                if ((sure ? c.InBounds(map) : OnDeck(map, c)) && !c.Roofed(map) && !map.areaManager.NoRoof[c])
                    whole.Add(c);
            if (whole.Count == 0)
                return;
            HashSet<IntVec3> shell = new HashSet<IntVec3>(deck);
            float damage = CrashSettings.Damage;
            HashSet<IntVec3> open = new HashSet<IntVec3>(), dry = new HashSet<IntVec3>();
            List<IntVec3> all = new List<IntVec3>(whole);
            int holes = GenMath.RoundRandom(all.Count / 60f * Rand.Range(0.3f, 1.7f) * damage);
            for (int i = 0; i < holes; i++)
                Tear(open, all.RandomElement(), Rand.Range(1.2f, 3.4f));
            foreach (IntVec3 c in all)
            {
                Building edifice = c.GetEdifice(map);
                if (edifice == null || !edifice.def.holdsRoof)
                {
                    // Deck running out into the open: the hull is breached here.
                    for (int i = 0; i < 4; i++)
                    {
                        IntVec3 n = c + GenAdj.CardinalDirections[i];
                        if (n.InBounds(map) && !shell.Contains(n) && !OnDeck(map, n) && n.GetEdifice(map) == null)
                        {
                            Tear(open, c, Rand.Chance(damage) ? Rand.Range(0.9f, 2.3f) : 0.1f);
                            break;
                        }
                    }
                }
                foreach (Thing t in c.GetThingList(map))
                {
                    if (t is Fire)
                        Tear(open, c, 1.9f);
                    else if (t.TryGetComp<CompPowerBattery>() != null)
                        dry.Add(c);     // rain in a battery is a short circuit
                }
            }
            open.ExceptWith(dry);
            foreach (IntVec3 c in all)
                foreach (Thing t in c.GetThingList(map))
                    if (NeedsSky(t))
                        foreach (IntVec3 x in t.OccupiedRect().ExpandedBy(1))
                            open.Add(x);
            List<IntVec3> on = new List<IntVec3>();
            foreach (IntVec3 c in all)
                if (!open.Contains(c))
                {
                    map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                    on.Add(c);
                }
            // Whatever nothing holds up is gone already, not waiting to fall on someone.
            for (int pass = 0; pass < 6; pass++)
            {
                List<IntVec3> loose = on.FindAll(delegate (IntVec3 c) { return !RoofCollapseUtility.WithinRangeOfRoofHolder(c, map); });
                if (loose.Count == 0)
                    break;
                foreach (IntVec3 c in loose)
                {
                    map.roofGrid.SetRoof(c, null);
                    on.Remove(c);
                }
            }
            // What came down lies about under the holes.
            foreach (IntVec3 c in all)
                if (!c.Roofed(map) && c.Standable(map) && Rand.Chance(0.3f * damage))
                    FilthMaker.TryMakeFilth(c, map, ThingDefOf.Filth_RubbleBuilding, 1);
        }

        static void Tear(HashSet<IntVec3> open, IntVec3 at, float radius)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(at, radius, true))
                open.Add(c);
        }

        /// <summary>A roof the ship came with, taken off so that <see cref="Roof"/> can put back what's left of it.</summary>
        public static void Unroof(Map map, List<IntVec3> deck)
        {
            foreach (IntVec3 c in deck)
            {
                RoofDef roof = c.GetRoof(map);
                if (roof != null && !roof.isThickRoof)
                    map.roofGrid.SetRoof(c, null);
            }
        }

        /// <summary>
        /// A game saved before 0.9.102: everything that crashed gets what it should have landed with, if that was
        /// lately. A gravship the colony flies is left alone.
        /// </summary>
        public static void Refit(GameComponent_ShipWreck w)
        {
            if (Find.TickManager.TicksGame > 10 * GenDate.TicksPerDay)
                return;
            if (w.wreckMap < 0 && ScenPart_CrashLanding.Current == null)
                return;
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;
                HashSet<IntVec3> deck = new HashSet<IntVec3>();
                foreach (IntVec3 c in map.AllCells)
                    if (OnDeck(map, c))
                        deck.Add(c);
                Queue<IntVec3> flown = new Queue<IntVec3>();
                foreach (Building b in map.listerBuildings.allBuildingsColonist)
                    if (b.def.defName == "GravEngine")
                        foreach (IntVec3 c in b.OccupiedRect())
                            if (deck.Remove(c))
                                flown.Enqueue(c);
                while (flown.Count > 0)
                {
                    IntVec3 c = flown.Dequeue();
                    for (int i = 0; i < 4; i++)
                    {
                        IntVec3 n = c + GenAdj.CardinalDirections[i];
                        if (deck.Remove(n))
                            flown.Enqueue(n);
                    }
                }
                if (deck.Count == 0)
                    continue;
                List<IntVec3> cells = new List<IntVec3>(deck);
                Wire(map, cells);
                Roof(map, cells);
            }
        }
    }
}
