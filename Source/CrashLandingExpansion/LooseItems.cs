using System.Collections.Generic;
using RimWorld;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Cargo and loot are put down room by room, before the hull is given its final shape, and spill over where a
    /// room is full: some of it can end up on a console, in a gap in the hull, or outside a corner that was cut
    /// away. Once a piece stands as it will be, this moves those to the nearest bare deck inside.
    /// </summary>
    public static class LooseItems
    {
        static bool Deck(Map map, IntVec3 c)
        {
            if (!c.InBounds(map))
                return false;
            if (SectionHull.IsDeck(map, c))
                return true;
            TerrainDef f = map.terrainGrid.FoundationAt(c);
            return f != null && f.IsSubstructure;
        }

        /// <summary>Deck with deck all round it: not on the line of the hull, where a wall is or was.</summary>
        static bool Inside(Map map, IntVec3 c)
        {
            for (int i = 0; i < 9; i++)
                if (!Deck(map, c + GenRadial.RadialPattern[i]))
                    return false;
            return true;
        }

        static bool IsChunk(Thing t)
        {
            if (t.def.thingCategories == null)
                return false;
            foreach (ThingCategoryDef cat in t.def.thingCategories)
                if (cat == ThingCategoryDefOf.Chunks || cat == ThingCategoryDefOf.StoneChunks || cat.parent == ThingCategoryDefOf.Chunks)
                    return true;
            return false;
        }

        /// <summary>Things may lie on shelves, hoppers and tables; not on (or in) any other fitting.</summary>
        static bool OnFitting(Map map, IntVec3 c)
        {
            Building b = c.GetEdifice(map);
            return b != null && !(b is Building_Storage) && b.def.surfaceType == SurfaceType.None && !(b is Building_Door);
        }

        /// <param name="firstNew">Only things made for this piece: with this id or a later one.</param>
        public static void Tidy(Map map, CellRect area, int firstNew)
        {
            List<Thing> stray = new List<Thing>();
            List<IntVec3> free = new List<IntVec3>();
            foreach (IntVec3 c in area.ExpandedBy(4).ClipInsideMap(map))
            {
                List<Thing> things = c.GetThingList(map);
                bool item = false, pawn = false;
                bool inside = Inside(map, c);
                bool blocked = OnFitting(map, c);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing t = things[i];
                    if (t is Pawn)
                        pawn = true;
                    if (t.def.category != ThingCategory.Item)
                        continue;
                    item = true;
                    if (t.thingIDNumber < firstNew)
                        continue;
                    // Wreckage lies where it falls, unless it's on top of something.
                    if (blocked || (!inside && !IsChunk(t) && !(c.GetEdifice(map) is Building_Storage)))
                        stray.Add(t);
                }
                if (inside && !item && !pawn && c.Standable(map) && c.GetEdifice(map) == null)
                    free.Add(c);
            }
            foreach (Thing t in stray)
            {
                int best = -1;
                float bestDist = float.MaxValue;
                for (int i = 0; i < free.Count; i++)
                {
                    float d = free[i].DistanceToSquared(t.Position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = i;
                    }
                }
                if (best < 0)
                    return;   // no room left inside
                IntVec3 to = free[best];
                free.RemoveAt(best);
                t.DeSpawn(DestroyMode.Vanish);
                GenSpawn.Spawn(t, to, map, t.Rotation);
            }
        }
    }
}
