using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// One hull around a whole ship section, so it reads as one ship and not boxes in a row: the outer sides run
    /// straight at the depth of the deepest module, the four corners are bevelled, and any space between a
    /// shallower module and the outer hull is decked over and opened into the next compartment (a door, if it's a
    /// whole room). Damage the modules already took is left alone: only new hull is built.
    /// </summary>
    public static class SectionHull
    {
        static readonly IntVec3[] Four = { IntVec3.North, IntVec3.East, IntVec3.South, IntVec3.West };

        public static bool IsHull(Thing t)
        {
            if (t == null)
                return false;
            string n = t.def.defName;
            return n == "GravshipHull" || n == "CLE_ShipWreckedHull";
        }

        /// <summary>Ship's deck underfoot: gravship substructure or Save Our Ship 2 deck plating.</summary>
        public static bool IsDeck(Map map, IntVec3 c)
        {
            TerrainDef t = c.GetTerrain(map);
            return t != null && (t.IsSubstructure || t.defName == "CLE_ShipWreckFloor");
        }

        /// <param name="body">The corridor and the modules either side of it.</param>
        /// <param name="caps">The bow and stern compartments, beyond the corridor's ends.</param>
        /// <param name="modules">Each side module's rectangle, its own hull included.</param>
        /// <param name="rots">Each side module's rotation: it faces away from the corridor (its door is on the far side).</param>
        /// <param name="corridor">The corridor's cells, its hull included.</param>
        /// <param name="square">Corners left square (where the slice was torn from the rest of the ship).</param>
        public static void Smooth(Map map, CellRect body, List<CellRect> caps, List<CellRect> modules, List<Rot4> rots, HashSet<IntVec3> corridor, HashSet<IntVec3> square)
        {
            TerrainDef deck = DefDatabase<TerrainDef>.GetNamedSilentFail("Substructure");
            ThingDef hull = DefDatabase<ThingDef>.GetNamedSilentFail("GravshipHull");
            if (deck == null || hull == null)
                return;
            HashSet<IntVec3> shape = new HashSet<IntVec3>();
            foreach (IntVec3 c in body)
                shape.Add(c);
            HashSet<IntVec3> capCells = new HashSet<IntVec3>();
            foreach (CellRect r in caps)
                foreach (IntVec3 c in r)
                {
                    shape.Add(c);
                    capCells.Add(c);
                }
            HashSet<IntVec3> covered = new HashSet<IntVec3>(corridor);
            foreach (CellRect r in modules)
                foreach (IntVec3 c in r)
                    covered.Add(c);
            foreach (IntVec3 c in capCells)
                covered.Add(c);

            // Bevelled corners wherever the outline turns outward: as deep as each will go without cutting into a
            // fitting, a door or the corridor.
            HashSet<IntVec3> cut = new HashSet<IntVec3>();
            List<CellRect> parts = new List<CellRect>(caps);
            parts.Add(body);
            foreach (CellRect r in parts)
            {
                Corner(map, shape, corridor, square, r.minX, r.minZ, 1, 1, cut);
                Corner(map, shape, corridor, square, r.maxX, r.minZ, -1, 1, cut);
                Corner(map, shape, corridor, square, r.minX, r.maxZ, 1, -1, cut);
                Corner(map, shape, corridor, square, r.maxX, r.maxZ, -1, -1, cut);
            }
            foreach (IntVec3 c in cut)
                Clear(map, c);

            List<Thing> built = new List<Thing>();
            List<IntVec3> filled = new List<IntVec3>();
            HashSet<IntVec3> open = new HashSet<IntVec3>();

            // A module shallower than its row reaches out to the hull: its side walls carried on, its room
            // enlarged (or, for a deep gap, a hold of its own behind a door).
            for (int m = 0; m < modules.Count; m++)
                Extend(map, body, shape, cut, modules[m], rots[m], deck, hull, covered, filled, built);

            foreach (IntVec3 c in shape)
            {
                if (!c.InBounds(map) || cut.Contains(c))
                    continue;
                bool edge = Edge(shape, cut, c);
                if (!covered.Contains(c))
                {
                    // Between a module and the outer hull: decked over, unless it's over deep water.
                    if (!ModuleLanding.Holds(map, c))
                        continue;
                    if (map.terrainGrid.FoundationAt(c) == null && map.terrainGrid.UnderTerrainAt(c) == null)
                        map.terrainGrid.SetTerrain(c, deck);
                    filled.Add(c);
                    if (edge || NextTo(capCells, c))
                        Wall(map, c, hull, built);
                    else
                        open.Add(c);
                }
                else if (edge && NearCut(cut, c) && ModuleLanding.Holds(map, c))
                {
                    // The bevel's diagonal through a module: hull along it, two thick so it's sealed.
                    Wall(map, c, hull, built);
                }
            }

            // Each space left between module and hull opens into the compartment beside it.
            HashSet<IntVec3> seen = new HashSet<IntVec3>();
            foreach (IntVec3 start in open)
            {
                if (seen.Contains(start))
                    continue;
                List<IntVec3> region = new List<IntVec3>();
                Queue<IntVec3> queue = new Queue<IntVec3>();
                queue.Enqueue(start);
                seen.Add(start);
                while (queue.Count > 0)
                {
                    IntVec3 c = queue.Dequeue();
                    region.Add(c);
                    for (int i = 0; i < 4; i++)
                    {
                        IntVec3 n = c + Four[i];
                        if (open.Contains(n) && !seen.Contains(n) && n.GetEdifice(map) == null)
                        {
                            seen.Add(n);
                            queue.Enqueue(n);
                        }
                    }
                }
                Join(map, region, modules, corridor, built);
            }

            ShipStyle.Restyle(built, map);
            ShipStyle.Plate(filled, map);
            ShipStyle.Dress(filled, map);
        }

        static bool NextTo(HashSet<IntVec3> cells, IntVec3 c)
        {
            for (int i = 0; i < 4; i++)
                if (cells.Contains(c + Four[i]))
                    return true;
            return false;
        }

        /// <summary>Bevels the corner at (cx, cz), whose inside is towards (sx, sz), if the outline turns outward there.</summary>
        static void Corner(Map map, HashSet<IntVec3> shape, HashSet<IntVec3> corridor, HashSet<IntVec3> square, int cx, int cz, int sx, int sz, HashSet<IntVec3> cut)
        {
            IntVec3 c = new IntVec3(cx, 0, cz);
            if (square.Contains(c) || !shape.Contains(c))
                return;
            if (shape.Contains(new IntVec3(cx - sx, 0, cz)) || shape.Contains(new IntVec3(cx, 0, cz - sz)))
                return;
            CutCorner(map, shape, corridor, cx, cz, sx, sz, cut);
        }

        static void Extend(Map map, CellRect area, HashSet<IntVec3> shape, HashSet<IntVec3> cut, CellRect r, Rot4 rot, TerrainDef deck, ThingDef hull, HashSet<IntVec3> covered, List<IntVec3> filled, List<Thing> built)
        {
            IntVec3 f = rot.FacingCell;
            CellRect ext;
            if (f == IntVec3.North)
                ext = new CellRect(r.minX, r.maxZ + 1, r.Width, area.maxZ - r.maxZ);
            else if (f == IntVec3.South)
                ext = new CellRect(r.minX, area.minZ, r.Width, r.minZ - area.minZ);
            else if (f == IntVec3.East)
                ext = new CellRect(r.maxX + 1, r.minZ, area.maxX - r.maxX, r.Height);
            else
                ext = new CellRect(area.minX, r.minZ, r.minX - area.minX, r.Height);
            if (ext.Width <= 0 || ext.Height <= 0)
                return;
            bool vertical = f.x == 0;
            int depth = vertical ? ext.Height : ext.Width;
            foreach (IntVec3 c in ext)
            {
                if (!c.InBounds(map) || cut.Contains(c) || covered.Contains(c) || !ModuleLanding.Holds(map, c))
                    continue;
                covered.Add(c);
                if (map.terrainGrid.FoundationAt(c) == null && map.terrainGrid.UnderTerrainAt(c) == null)
                    map.terrainGrid.SetTerrain(c, deck);
                filled.Add(c);
                bool side = vertical ? (c.x == ext.minX || c.x == ext.maxX) : (c.z == ext.minZ || c.z == ext.maxZ);
                if (side || Edge(shape, cut, c))
                    Wall(map, c, hull, built);
            }
            // The module's old outer wall, between its corners.
            List<IntVec3> old = new List<IntVec3>();
            int lo = vertical ? r.minX + 1 : r.minZ + 1, hi = vertical ? r.maxX - 1 : r.maxZ - 1;
            for (int a = lo; a <= hi; a++)
            {
                IntVec3 c;
                if (f == IntVec3.North)
                    c = new IntVec3(a, 0, r.maxZ);
                else if (f == IntVec3.South)
                    c = new IntVec3(a, 0, r.minZ);
                else if (f == IntVec3.East)
                    c = new IntVec3(r.maxX, 0, a);
                else
                    c = new IntVec3(r.minX, 0, a);
                if (c.InBounds(map) && IsHull(c.GetEdifice(map)) && (c + f).InBounds(map) && covered.Contains(c + f) && IsDeck(map, c + f))
                    old.Add(c);
            }
            if (old.Count == 0)
                return;
            if (depth <= 2)
            {
                foreach (IntVec3 c in old)
                    c.GetEdifice(map).Destroy(DestroyMode.Vanish);
                return;
            }
            IntVec3 at = old[old.Count / 2];
            at.GetEdifice(map).Destroy(DestroyMode.Vanish);
            built.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.Steel), at, map));
        }

        static void CutCorner(Map map, HashSet<IntVec3> shape, HashSet<IntVec3> corridor, int cx, int cz, int sx, int sz, HashSet<IntVec3> cut)
        {
            for (int d = 4; d >= 2; d--)
            {
                List<IntVec3> cells = new List<IntVec3>();
                bool ok = true;
                for (int i = 0; i < d && ok; i++)
                {
                    for (int j = 0; i + j < d && ok; j++)
                    {
                        IntVec3 c = new IntVec3(cx + i * sx, 0, cz + j * sz);
                        if (!shape.Contains(c) || corridor.Contains(c))
                        {
                            ok = false;
                            break;
                        }
                        if (!c.InBounds(map))
                            continue;
                        Building b = c.GetEdifice(map);
                        if ((b != null && !IsHull(b)) || c.GetFirstPawn(map) != null)
                            ok = false;
                        cells.Add(c);
                    }
                }
                // The new hull runs along the cut, two thick: a fitting standing there would be left as part of the
                // outside of the ship, with a gap either side of it.
                for (int i = 0; i <= d + 1 && ok; i++)
                {
                    for (int j = Math.Max(0, d - i); i + j <= d + 1 && ok; j++)
                    {
                        IntVec3 c = new IntVec3(cx + i * sx, 0, cz + j * sz);
                        Building b = shape.Contains(c) && c.InBounds(map) ? c.GetEdifice(map) : null;
                        if (b != null && !IsHull(b))
                            ok = false;
                    }
                }
                if (!ok)
                    continue;
                foreach (IntVec3 c in cells)
                    cut.Add(c);
                return;
            }
        }

        /// <summary>Takes away hull and deck: open ground again.</summary>
        public static void Clear(Map map, IntVec3 c)
        {
            if (!c.InBounds(map))
                return;
            Building b = c.GetEdifice(map);
            if (b != null && IsHull(b))
                b.Destroy(DestroyMode.Vanish);
            TerrainGrid g = map.terrainGrid;
            TerrainDef top = g.TopTerrainAt(c);
            if (top != null && top.defName == "CLE_ShipWreckFloor" && g.UnderTerrainAt(c) != null)
                g.RemoveTopLayer(c, false);
            TerrainDef f = g.FoundationAt(c);
            if (f != null && f.IsSubstructure)
                g.RemoveFoundation(c, false);
        }

        /// <summary>On the hull's outline: next to (or diagonally next to) somewhere outside the ship.</summary>
        static bool Edge(HashSet<IntVec3> shape, HashSet<IntVec3> cut, IntVec3 c)
        {
            for (int i = 0; i < 8; i++)
            {
                IntVec3 n = c + GenAdj.AdjacentCells[i];
                if (!shape.Contains(n) || cut.Contains(n))
                    return true;
            }
            return false;
        }

        static bool NearCut(HashSet<IntVec3> cut, IntVec3 c)
        {
            for (int i = 0; i < 8; i++)
                if (cut.Contains(c + GenAdj.AdjacentCells[i]))
                    return true;
            return false;
        }

        static void Wall(Map map, IntVec3 c, ThingDef hull, List<Thing> built)
        {
            if (c.GetEdifice(map) != null)
                return;
            Thing w = ThingMaker.MakeThing(hull, hull.MadeFromStuff ? ThingDefOf.Steel : null);
            w.HitPoints = Mathf.Max(1, Mathf.RoundToInt(w.MaxHitPoints * Rand.Range(0.4f, 0.9f)));
            built.Add(GenSpawn.Spawn(w, c, map, Rot4.North, WipeMode.VanishOrMoveAside));
        }

        /// <summary>
        /// Opens a space into the compartment (or corridor) it shares the most wall with: a shallow strip loses the
        /// wall and becomes part of the room; anything deeper is a compartment of its own, with a door.
        /// </summary>
        static void Join(Map map, List<IntVec3> region, List<CellRect> modules, HashSet<IntVec3> corridor, List<Thing> built)
        {
            Dictionary<int, List<IntVec3>> walls = new Dictionary<int, List<IntVec3>>();
            HashSet<IntVec3> taken = new HashSet<IntVec3>();
            foreach (IntVec3 v in region)
            {
                for (int i = 0; i < 4; i++)
                {
                    IntVec3 h = v + Four[i];
                    IntVec3 o = h + Four[i];
                    if (taken.Contains(h) || !h.InBounds(map) || !o.InBounds(map) || !IsHull(h.GetEdifice(map)))
                        continue;
                    Building ob = o.GetEdifice(map);
                    if ((ob != null && (IsHull(ob) || ob.def.passability == Traversability.Impassable)) || !IsDeck(map, o))
                        continue;
                    int key = -1;
                    if (!corridor.Contains(o))
                    {
                        key = -2;
                        for (int m = 0; m < modules.Count; m++)
                        {
                            if (modules[m].Contains(o))
                            {
                                key = m;
                                break;
                            }
                        }
                        if (key == -2)
                            continue;
                    }
                    List<IntVec3> list;
                    if (!walls.TryGetValue(key, out list))
                    {
                        list = new List<IntVec3>();
                        walls[key] = list;
                    }
                    list.Add(h);
                    taken.Add(h);
                }
            }
            List<IntVec3> best = null;
            foreach (KeyValuePair<int, List<IntVec3>> kv in walls)
            {
                if (best == null || kv.Value.Count > best.Count)
                    best = kv.Value;
            }
            if (best == null || best.Count == 0)
                return;
            float depth = region.Count / (float)best.Count;
            if (depth <= 2.5f)
            {
                foreach (IntVec3 h in best)
                {
                    Building b = h.GetEdifice(map);
                    if (b != null)
                        b.Destroy(DestroyMode.Vanish);
                }
                return;
            }
            best.Sort(delegate (IntVec3 a, IntVec3 b) { return a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z); });
            IntVec3 at = best[best.Count / 2];
            Building wall = at.GetEdifice(map);
            if (wall != null)
                wall.Destroy(DestroyMode.Vanish);
            built.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.Steel), at, map));
        }

        /// <summary>
        /// Doors out of the ship are its airlocks: Vanilla Gravship Expanded's airlock door on a gravship, if it's
        /// there (Save Our Ship 2's ships get their own airlocks from the restyle). A door is outward if open
        /// ground lies on one side of it.
        /// </summary>
        public static void OuterDoors(Map map, CellRect area)
        {
            if (ShipStyle.SosActive)
                return;
            ThingDef airlock = DefDatabase<ThingDef>.GetNamedSilentFail("VGE_AirlockDoor");
            if (airlock == null)
                return;
            List<Building_Door> doors = new List<Building_Door>();
            foreach (IntVec3 c in area.ClipInsideMap(map))
            {
                Building_Door d = c.GetEdifice(map) as Building_Door;
                if (d != null && d.def != airlock && d.Position == c && (d.def == ThingDefOf.Door || d.def.defName == "Autodoor"))
                    doors.Add(d);
            }
            foreach (Building_Door d in doors)
            {
                IntVec3 c = d.Position;
                bool outward = false;
                for (int i = 0; i < 4 && !outward; i++)
                {
                    IntVec3 n = c + Four[i];
                    if (n.InBounds(map) && !IsDeck(map, n) && n.GetEdifice(map) == null && n.Standable(map))
                        outward = true;
                }
                if (!outward)
                    continue;
                float health = d.HitPoints / (float)Math.Max(1, d.MaxHitPoints);
                Faction faction = d.Faction;
                d.Destroy(DestroyMode.Vanish);
                Thing n2 = ThingMaker.MakeThing(airlock, airlock.MadeFromStuff ? ThingDefOf.Steel : null);
                n2.HitPoints = Mathf.Max(1, Mathf.RoundToInt(n2.MaxHitPoints * health));
                if (faction != null && n2.def.CanHaveFaction)
                    n2.SetFaction(faction);
                GenSpawn.Spawn(n2, c, map);
            }
        }
    }
}
