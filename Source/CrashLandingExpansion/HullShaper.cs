using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Turns a landed module's box of hull into the outline of a piece of a ship: bevelled corners, side pods,
    /// a tapered nose, a connector stub torn off where the rest of the ship used to be, and wing struts.
    /// Every change is checked cell by cell first (nothing built over another structure, the player's things,
    /// water or the map edge, nothing cut away from under the module's own fittings), and skipped if it doesn't
    /// fit, so the module always stays a closed room except where the stub is torn open.
    /// Works on hull and substructure only, before the module is restyled and broken up.
    /// </summary>
    public static class HullShaper
    {
        const int South = 0, North = 1, West = 2, East = 3;

        class Shape
        {
            public Map map;
            public CellRect rect;
            public ThingDef hull;
            public ThingDef stuff;
            public TerrainDef deck;
            public List<Thing> spawned;
            public HashSet<IntVec3> built = new HashSet<IntVec3>();
        }

        /// <param name="inSection">
        /// Part of a ship section: the module sits between its neighbours and the corridor, so only its outer
        /// side (the one away from its door) is reshaped.
        /// </param>
        /// <returns>The cells of the hull it built, which hold the outline: the crash dents them but doesn't tear them away.</returns>
        public static HashSet<IntVec3> Reshape(Map map, List<Thing> spawned, List<IntVec3> newDeck, bool inSection)
        {
            return Reshape(map, spawned, newDeck, inSection, false);
        }

        /// <param name="bow">The ship's bow: only a nose, on the side away from the door, and that side's corners.</param>
        public static HashSet<IntVec3> Reshape(Map map, List<Thing> spawned, List<IntVec3> newDeck, bool inSection, bool bow)
        {
            HashSet<IntVec3> none = new HashSet<IntVec3>();
            ThingDef hullDef = DefDatabase<ThingDef>.GetNamedSilentFail("GravshipHull");
            TerrainDef deck = DefDatabase<TerrainDef>.GetNamedSilentFail("Substructure");
            if (hullDef == null || deck == null || newDeck.Count == 0)
                return none;
            Shape s = new Shape();
            s.map = map;
            s.hull = hullDef;
            s.deck = deck;
            s.spawned = spawned;
            s.rect = CellRect.FromLimits(newDeck[0], newDeck[0]);
            foreach (IntVec3 c in newDeck)
                s.rect = s.rect.Encapsulate(c);
            if (s.rect.Width < 5 || s.rect.Height < 5)
                return none;   // hull fragments: already scraps
            foreach (Thing t in spawned)
            {
                if (t.def == hullDef)
                {
                    s.stuff = t.Stuff;
                    break;
                }
            }

            int doorSide = DoorSide(s);
            if ((inSection || bow) && doorSide < 0)
                return none;
            if (bow)
            {
                int front = Opposite(doorSide);
                Corners(s, front);
                int lo, hi;
                if (HullRun(s, front, out lo, out hi))
                    Nose(s, front, lo, hi, true);
                spawned.RemoveAll(delegate (Thing t) { return t.Destroyed; });
                return s.built;
            }
            List<int> sides = new List<int>();
            for (int side = 0; side < 4; side++)
            {
                if (side == doorSide)
                    continue;
                if (inSection && (doorSide < 0 || side != Opposite(doorSide)))
                    continue;
                sides.Add(side);
            }

            // Corners first, so the features below only open up walls that are still standing.
            Corners(s, inSection ? Opposite(doorSide) : -1);

            sides.Shuffle();
            int features = inSection ? 1 : (Rand.Chance(0.4f) ? 2 : 1);
            int done = 0;
            foreach (int side in sides)
            {
                if (done >= features)
                    break;
                if (Feature(s, side))
                    done++;
            }
            spawned.RemoveAll(delegate (Thing t) { return t.Destroyed; });
            return s.built;
        }

        static int Opposite(int side)
        {
            return side == South ? North : side == North ? South : side == West ? East : West;
        }

        static int Length(Shape s, int side)
        {
            return side == South || side == North ? s.rect.Width : s.rect.Height;
        }

        /// <summary>The cell <paramref name="along"/> the side from its low end, <paramref name="depth"/> out from its wall (negative is inside).</summary>
        static IntVec3 At(Shape s, int side, int along, int depth)
        {
            CellRect r = s.rect;
            switch (side)
            {
                case South: return new IntVec3(r.minX + along, 0, r.minZ - depth);
                case North: return new IntVec3(r.minX + along, 0, r.maxZ + depth);
                case West: return new IntVec3(r.minX - depth, 0, r.minZ + along);
                default: return new IntVec3(r.maxX + depth, 0, r.minZ + along);
            }
        }

        static int DoorSide(Shape s)
        {
            foreach (Thing t in s.spawned)
            {
                if (!(t is Building_Door) || t.Destroyed)
                    continue;
                IntVec3 c = t.Position;
                if (c.z == s.rect.minZ) return South;
                if (c.z == s.rect.maxZ) return North;
                if (c.x == s.rect.minX) return West;
                if (c.x == s.rect.maxX) return East;
            }
            return -1;
        }

        static bool IsHull(Shape s, IntVec3 c)
        {
            Building b = c.InBounds(s.map) ? c.GetEdifice(s.map) : null;
            return b != null && b.def == s.hull;
        }

        /// <summary>Deck of this module's room: substructure inside the box with no wall or door on it.</summary>
        static bool IsRoomFloor(Shape s, IntVec3 c)
        {
            if (!s.rect.Contains(c) || !c.InBounds(s.map) || s.map.terrainGrid.FoundationAt(c) == null)
                return false;
            Building b = c.GetEdifice(s.map);
            return b == null || (b.def != s.hull && !(b is Building_Door));
        }

        /// <summary>Somewhere new hull or deck can go: open ground, clear of everything.</summary>
        static bool Free(Shape s, IntVec3 c)
        {
            Map map = s.map;
            if (!c.InBounds(map) || c.x < 2 || c.z < 2 || c.x >= map.Size.x - 2 || c.z >= map.Size.z - 2)
                return false;
            if (s.rect.Contains(c) || c.GetEdifice(map) != null)
                return false;
            TerrainGrid g = map.terrainGrid;
            if (g.FoundationAt(c) != null || g.UnderTerrainAt(c) != null || g.TempTerrainAt(c) != null)
                return false;
            TerrainDef terrain = c.GetTerrain(map);
            if (terrain.IsWater || terrain.passability == Traversability.Impassable)
                return false;
            RoofDef roof = c.GetRoof(map);
            if (roof != null && roof.isThickRoof)
                return false;
            foreach (Thing t in c.GetThingList(map))
            {
                if (t.def.category == ThingCategory.Building || t is Pawn || (t.Faction != null && t.Faction == Faction.OfPlayer))
                    return false;
            }
            return true;
        }

        static void Build(Shape s, IntVec3 c, bool wall)
        {
            if (s.map.terrainGrid.FoundationAt(c) == null)
                s.map.terrainGrid.SetTerrain(c, s.deck);
            if (!wall)
                return;
            Thing w = ThingMaker.MakeThing(s.hull, s.hull.MadeFromStuff ? (s.stuff ?? GenStuff.DefaultStuffFor(s.hull)) : null);
            s.spawned.Add(GenSpawn.Spawn(w, c, s.map, Rot4.North, WipeMode.VanishOrMoveAside));
            s.built.Add(c);
        }

        static void Clear(Shape s, IntVec3 c)
        {
            Building b = c.GetEdifice(s.map);
            if (b != null && b.def == s.hull)
                b.Destroy(DestroyMode.Vanish);
            if (s.map.terrainGrid.FoundationAt(c) != null)
                s.map.terrainGrid.RemoveFoundation(c, false);
        }

        // ---- Corners -------------------------------------------------------------------------------------

        /// <summary>
        /// Bevels corners: the corner is cut away along a diagonal of hull two pieces thick, so the hull joins up
        /// along it as walls only do side by side. Left square where the cut would take a fitting or door, or
        /// open the room. In a section only the outer side's corners.
        /// </summary>
        static void Corners(Shape s, int onlySide)
        {
            CellRect r = s.rect;
            int max = Math.Min(4, (Math.Min(r.Width, r.Height) - 3) / 2 + 1);
            for (int k = 0; k < 4; k++)
            {
                bool west = k == 0 || k == 2, south = k < 2;
                if (onlySide >= 0)
                {
                    bool ok = (onlySide == South && south) || (onlySide == North && !south)
                        || (onlySide == West && west) || (onlySide == East && !west);
                    if (!ok)
                        continue;
                }
                if (!Rand.Chance(0.65f) || max < 2)
                    continue;
                float roll = Rand.Value;
                int d = roll < 0.3f ? 2 : roll < 0.75f ? 3 : 4;
                d = Math.Min(d, max);
                IntVec3 corner = new IntVec3(west ? r.minX : r.maxX, 0, south ? r.minZ : r.maxZ);
                int sx = west ? 1 : -1, sz = south ? 1 : -1;
                Chamfer(s, corner, sx, sz, d);
            }
        }

        /// <summary>Cells i + j &lt; d - 1 from the corner are cut away; the diagonals i + j = d - 1 and d become hull.</summary>
        static void Chamfer(Shape s, IntVec3 corner, int sx, int sz, int d)
        {
            if (!IsHull(s, corner))
                return;
            List<IntVec3> cut = new List<IntVec3>();
            List<IntVec3> wall = new List<IntVec3>();
            for (int i = 0; i <= d; i++)
            {
                for (int j = 0; i + j <= d; j++)
                {
                    IntVec3 c = new IntVec3(corner.x + sx * i, 0, corner.z + sz * j);
                    bool edge = i == 0 || j == 0;
                    if (i + j < d - 1 || (i + j == d - 1 && !edge))
                    {
                        // Cut away or rebuilt as hull: only bare hull or bare deck.
                        foreach (Thing t in c.GetThingList(s.map))
                        {
                            if (t.def != s.hull)
                                return;
                        }
                        if (i + j < d - 1)
                            cut.Add(c);
                        else if (!IsHull(s, c))
                            wall.Add(c);
                    }
                    else if (edge)
                    {
                        if (!IsHull(s, c))
                            return;   // the new diagonal must meet standing wall at both ends
                    }
                    else
                    {
                        if (!IsRoomFloor(s, c) || c.GetEdifice(s.map) != null)
                            return;
                        wall.Add(c);
                    }
                }
            }
            foreach (IntVec3 c in cut)
                Clear(s, c);
            foreach (IntVec3 c in wall)
                Build(s, c, true);
        }

        // ---- Side features -------------------------------------------------------------------------------

        /// <summary>The longest unbroken run of hull along a side (corners included), as [lo, hi].</summary>
        static bool HullRun(Shape s, int side, out int lo, out int hi)
        {
            lo = hi = -1;
            int len = Length(s, side), start = -1;
            for (int a = 0; a <= len; a++)
            {
                bool hull = a < len && IsHull(s, At(s, side, a, 0));
                if (hull && start < 0)
                    start = a;
                if (!hull && start >= 0)
                {
                    if (a - 1 - start > hi - lo)
                    {
                        lo = start;
                        hi = a - 1;
                    }
                    start = -1;
                }
            }
            return lo >= 0 && hi - lo >= 4;
        }

        static bool Feature(Shape s, int side)
        {
            int lo, hi;
            if (!HullRun(s, side, out lo, out hi))
                return false;
            int len = Length(s, side), other = side == South || side == North ? s.rect.Height : s.rect.Width;
            List<int> kinds = new List<int>();
            // 0 nose, 1 pods, 2 torn connector, 3 struts
            if (len <= other)
            {
                kinds.Add(0);
                kinds.Add(0);
            }
            kinds.Add(1);
            kinds.Add(1);
            kinds.Add(2);
            kinds.Add(3);
            kinds.Shuffle();
            foreach (int kind in kinds)
            {
                bool ok = false;
                switch (kind)
                {
                    case 0: ok = Nose(s, side, lo, hi); break;
                    case 1: ok = Pods(s, side, lo, hi); break;
                    case 2: ok = Connector(s, side, lo, hi); break;
                    case 3: ok = Struts(s, side, lo, hi); break;
                }
                if (ok)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Opens the wall cells <paramref name="joint"/> into new deck <paramref name="room"/> outside it, walling
        /// the new deck in with hull. Cells listed in <paramref name="open"/> are left without wall (torn open).
        /// Builds nothing unless all of it fits.
        /// </summary>
        static bool Grow(Shape s, int side, List<int> joint, HashSet<IntVec3> room, HashSet<IntVec3> open)
        {
            return Grow(s, side, joint, room, open, false);
        }

        /// <param name="keepWall">Leave the wall standing: the new deck is a sealed compartment behind it.</param>
        static bool Grow(Shape s, int side, List<int> joint, HashSet<IntVec3> room, HashSet<IntVec3> open, bool keepWall)
        {
            foreach (int a in joint)
            {
                if (!IsHull(s, At(s, side, a, 0)) || (!keepWall && !IsRoomFloor(s, At(s, side, a, -1))))
                    return false;
            }
            HashSet<IntVec3> jointCells = new HashSet<IntVec3>();
            foreach (int a in joint)
                jointCells.Add(At(s, side, a, 0));
            HashSet<IntVec3> walls = new HashSet<IntVec3>();
            foreach (IntVec3 c in room)
            {
                if (!Free(s, c))
                    return false;
                for (int i = 0; i < 4; i++)
                {
                    IntVec3 n = c + GenAdj.CardinalDirections[i];
                    if (room.Contains(n) || jointCells.Contains(n) || s.rect.Contains(n) || (open != null && open.Contains(n)))
                        continue;
                    walls.Add(n);
                }
            }
            foreach (IntVec3 c in walls)
            {
                if (!Free(s, c))
                    return false;
            }
            // Hull only joins up side by side: where two pieces meet only at a corner (along a taper, round
            // a pod's corner), fill the outer cell between them so the hull reads as one wall.
            HashSet<IntVec3> fill = new HashSet<IntVec3>();
            HashSet<IntVec3> opened = keepWall ? new HashSet<IntVec3>() : jointCells;
            foreach (IntVec3 w in walls)
            {
                for (int dx = -1; dx <= 1; dx += 2)
                {
                    for (int dz = -1; dz <= 1; dz += 2)
                    {
                        IntVec3 diag = new IntVec3(w.x + dx, 0, w.z + dz);
                        if (!IsWall(s, diag, walls, fill, opened))
                            continue;
                        IntVec3 c1 = new IntVec3(w.x + dx, 0, w.z), c2 = new IntVec3(w.x, 0, w.z + dz);
                        if (IsWall(s, c1, walls, fill, opened) || IsWall(s, c2, walls, fill, opened))
                            continue;
                        IntVec3[] options = { c1, c2 };
                        foreach (IntVec3 o in options)
                        {
                            if (room.Contains(o) || jointCells.Contains(o) || s.rect.Contains(o) || (open != null && open.Contains(o)) || !Free(s, o))
                                continue;
                            fill.Add(o);
                            break;
                        }
                    }
                }
            }
            foreach (IntVec3 c in fill)
                walls.Add(c);
            foreach (IntVec3 c in jointCells)
            {
                Building b = keepWall ? null : c.GetEdifice(s.map);
                if (b != null)
                    b.Destroy(DestroyMode.Vanish);
            }
            foreach (IntVec3 c in room)
                Build(s, c, false);
            foreach (IntVec3 c in walls)
                Build(s, c, true);
            return true;
        }

        static bool IsWall(Shape s, IntVec3 c, HashSet<IntVec3> walls, HashSet<IntVec3> fill, HashSet<IntVec3> joint)
        {
            return walls.Contains(c) || fill.Contains(c) || (IsHull(s, c) && !joint.Contains(c));
        }

        /// <summary>A bow: the side runs out into a stepped taper, like the nose of a ship.</summary>
        static bool Nose(Shape s, int side, int lo, int hi)
        {
            return Nose(s, side, lo, hi, false);
        }

        static bool Nose(Shape s, int side, int lo, int hi, bool keepWall)
        {
            int a0 = lo + 1, a1 = hi - 1;   // interior along the wall
            int width = a1 - a0 + 1;
            if (width < 3)
                return false;
            int step = Rand.Chance(0.6f) ? 1 : 2;
            int depth = Math.Min(Rand.RangeInclusive(2, 5), (width - 1) / (2 * step) + 1);
            int skew = Rand.Chance(0.25f) ? (Rand.Bool ? 1 : -1) : 0;   // now and then lopsided
            HashSet<IntVec3> room = new HashSet<IntVec3>();
            for (int t = 1; t <= depth; t++)
            {
                int l = a0 + (t - 1) * step + (skew > 0 ? t - 1 : 0), h = a1 - (t - 1) * step - (skew < 0 ? t - 1 : 0);
                if (h < l)
                    break;
                for (int a = l; a <= h; a++)
                    room.Add(At(s, side, a, t));
            }
            List<int> joint = new List<int>();
            for (int a = a0; a <= a1; a++)
                joint.Add(a);
            return room.Count > 0 && Grow(s, side, joint, room, null, keepWall);
        }

        /// <summary>One pod, or a matching pair, bulging out of the side: sponsons, airlock bays, sensor blisters.</summary>
        static bool Pods(Shape s, int side, int lo, int hi)
        {
            int w = Rand.RangeInclusive(2, 4), depth = Rand.RangeInclusive(1, 3);
            int span = hi - lo - 1;   // along cells strictly inside the run
            if (span < w)
                return false;
            bool pair = span >= 2 * w + 3 && Rand.Chance(0.6f);
            List<int> starts = new List<int>();
            if (pair)
            {
                int inset = Rand.RangeInclusive(0, (span - 2 * w - 3) / 2);
                starts.Add(lo + 1 + inset);
                starts.Add(hi - 1 - inset - w + 1);
            }
            else
            {
                starts.Add(Rand.RangeInclusive(lo + 1, hi - w));
            }
            bool any = false;
            foreach (int a0 in starts)
            {
                HashSet<IntVec3> room = new HashSet<IntVec3>();
                List<int> joint = new List<int>();
                for (int a = a0; a < a0 + w; a++)
                {
                    joint.Add(a);
                    for (int t = 1; t <= depth; t++)
                        room.Add(At(s, side, a, t));
                }
                if (Grow(s, side, joint, room, null))
                    any = true;
            }
            return any;
        }

        /// <summary>
        /// A short connector where this piece was joined to the rest of the ship, torn off and open at the end.
        /// </summary>
        static bool Connector(Shape s, int side, int lo, int hi)
        {
            int w = Rand.Chance(0.5f) ? 1 : 2, length = Rand.RangeInclusive(2, 4);
            int mid = (lo + hi) / 2 + Rand.RangeInclusive(-1, 1);
            int a0 = Mathf.Clamp(mid - w / 2, lo + 1, hi - w);
            HashSet<IntVec3> room = new HashSet<IntVec3>();
            HashSet<IntVec3> open = new HashSet<IntVec3>();
            List<int> joint = new List<int>();
            for (int a = a0; a < a0 + w; a++)
            {
                joint.Add(a);
                for (int t = 1; t <= length; t++)
                    room.Add(At(s, side, a, t));
                open.Add(At(s, side, a, length + 1));
            }
            if (!Grow(s, side, joint, room, open))
                return false;
            // The torn end: its last walls ripped ragged.
            for (int a = a0 - 1; a <= a0 + w; a += w + 1)
            {
                IntVec3 c = At(s, side, a, length);
                Building b = c.InBounds(s.map) ? c.GetEdifice(s.map) : null;
                if (b != null && b.def == s.hull && Rand.Chance(0.5f))
                    b.Destroy(DestroyMode.Vanish);
            }
            return true;
        }

        /// <summary>A pair of struts or fins standing out from the hull, decked beneath.</summary>
        static bool Struts(Shape s, int side, int lo, int hi)
        {
            if (hi - lo < 6)
                return false;
            int length = Rand.RangeInclusive(2, 3);
            int inset = Rand.RangeInclusive(1, Math.Max(1, (hi - lo) / 3));
            int[] at = { lo + inset, hi - inset };
            List<IntVec3> cells = new List<IntVec3>();
            foreach (int a in at)
            {
                for (int t = 1; t <= length; t++)
                {
                    IntVec3 c = At(s, side, a, t);
                    if (!Free(s, c))
                        return false;
                    cells.Add(c);
                }
            }
            foreach (IntVec3 c in cells)
                Build(s, c, true);
            return true;
        }
    }
}
