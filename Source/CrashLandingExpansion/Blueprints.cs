using System;
using System.Collections.Generic;
using System.IO;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Ships drawn from [BTD] Gravship Blueprints (btd.remix.gravshipblueprints), when it's active: its .btd design
    /// files (the mod's own, and any the player saved) are read directly, so nothing of that mod's code is needed.
    /// A design is one whole gravship; it comes down cut into pieces along its length, like this mod's own designs.
    /// </summary>
    public class BlueprintShip
    {
        public const string Token = "BTD:any";
        public const string PackageId = "btd.remix.gravshipblueprints";

        public class Building
        {
            public string def, stuff;
            public int rot;
        }

        public class Cell
        {
            public int x, z;
            public string foundation, floor, roof;
            public List<Building> buildings = new List<Building>();
        }

        public string id, label, description;
        public List<Cell> cells = new List<Cell>();
        public int minX, maxX, minZ, maxZ;

        public int Width { get { return maxX - minX + 1; } }
        public int Height { get { return maxZ - minZ + 1; } }
        /// <summary>The long axis is east-west: pieces are cut across x.</summary>
        public bool AlongX { get { return Width >= Height; } }
        public int Length { get { return AlongX ? Width : Height; } }

        static List<BlueprintShip> all;

        public static bool Active
        {
            get { return ModsConfig.IsActive(PackageId); }
        }

        /// <summary>Every readable design big enough to be a ship (not a jumper or a shuttle).</summary>
        public static List<BlueprintShip> All
        {
            get
            {
                if (all == null)
                    all = Load();
                return all;
            }
        }

        public static BlueprintShip Named(string id)
        {
            foreach (BlueprintShip b in All)
                if (b.id == id)
                    return b;
            return null;
        }

        static List<BlueprintShip> Load()
        {
            List<BlueprintShip> list = new List<BlueprintShip>();
            if (!Active)
                return list;
            List<string> folders = new List<string>();
            ModMetaData mod = ModLister.GetActiveModWithIdentifier(PackageId, true);
            if (mod != null)
                folders.Add(Path.Combine(mod.RootDir.FullName, "Gravship Blueprints"));
            folders.Add(Path.Combine(GenFilePaths.ConfigFolderPath, "Gravship Blueprints"));
            folders.Add(Path.Combine(GenFilePaths.SaveDataFolderPath, "Gravship Blueprints"));
            HashSet<string> seen = new HashSet<string>();
            foreach (string folder in folders)
            {
                try
                {
                    if (!Directory.Exists(folder))
                        continue;
                    foreach (string file in Directory.GetFiles(folder, "*.btd", SearchOption.AllDirectories))
                    {
                        BlueprintShip b = Read(file);
                        if (b == null || b.cells.Count < 250 || seen.Contains(b.id))
                            continue;
                        seen.Add(b.id);
                        list.Add(b);
                    }
                }
                catch (Exception e)
                {
                    Log.Warning("[Crash Landing Expansion] Couldn't read gravship blueprints in " + folder + ": " + e.Message);
                }
            }
            return list;
        }

        static BlueprintShip Read(string file)
        {
            try
            {
                string[] lines = File.ReadAllLines(file);
                BlueprintShip b = new BlueprintShip();
                string folder = Path.GetFileName(Path.GetDirectoryName(file));
                b.id = folder + "/" + Path.GetFileNameWithoutExtension(file);
                bool tiles = false;
                b.minX = b.minZ = int.MaxValue;
                b.maxX = b.maxZ = int.MinValue;
                foreach (string raw in lines)
                {
                    string line = raw.Trim().TrimStart('\uFEFF');
                    if (line == "TILES_START") { tiles = true; continue; }
                    if (line == "TILES_END") { tiles = false; continue; }
                    if (!tiles)
                    {
                        if (line.StartsWith("label:")) b.label = line.Substring(6).Trim();
                        else if (line.StartsWith("desc:")) b.description = line.Substring(5).Trim();
                        continue;
                    }
                    string[] parts = line.Split('|');
                    string[] xyz = parts[0].Split(',');
                    if (xyz.Length < 3)
                        continue;
                    Cell c = new Cell();
                    if (!int.TryParse(xyz[0], out c.x) || !int.TryParse(xyz[2], out c.z))
                        continue;
                    for (int i = 1; i < parts.Length; i++)
                    {
                        string p = parts[i];
                        if (p.Length < 2 || p[1] != ':')
                            continue;
                        string v = p.Substring(2);
                        switch (p[0])
                        {
                            case 'f': c.foundation = v; break;
                            case 't': c.floor = v; break;
                            case 'r': c.roof = v; break;
                            case 'b':
                                foreach (string entry in v.Split(';'))
                                {
                                    string[] f = entry.Split(',');
                                    if (f.Length == 0 || f[0].NullOrEmpty())
                                        continue;
                                    Building bd = new Building();
                                    bd.def = f[0];
                                    bd.stuff = f.Length > 1 ? f[1] : null;
                                    int rot = 0;
                                    if (f.Length > 2)
                                        int.TryParse(f[2], out rot);
                                    bd.rot = ((rot % 4) + 4) % 4;
                                    c.buildings.Add(bd);
                                }
                                break;
                        }
                    }
                    b.cells.Add(c);
                    b.minX = Math.Min(b.minX, c.x);
                    b.maxX = Math.Max(b.maxX, c.x);
                    b.minZ = Math.Min(b.minZ, c.z);
                    b.maxZ = Math.Max(b.maxZ, c.z);
                }
                if (b.cells.Count == 0)
                    return null;
                if (b.label.NullOrEmpty())
                    b.label = Path.GetFileNameWithoutExtension(file).Replace('_', ' ');
                return b;
            }
            catch (Exception e)
            {
                Log.Warning("[Crash Landing Expansion] Couldn't read gravship blueprint " + file + ": " + e.Message);
                return null;
            }
        }

        /// <summary>Position along the long axis, from 0 at one end.</summary>
        public int Along(int x, int z)
        {
            return AlongX ? x - minX : z - minZ;
        }

        /// <summary>A building's footprint in the design's own coordinates.</summary>
        public static CellRect Footprint(Cell c, Building b, ThingDef def)
        {
            return GenAdj.OccupiedRect(new IntVec3(c.x, 0, c.z), new Rot4(b.rot), def.size);
        }

        HashSet<IntVec3> occupied;

        /// <summary>Whether the ship has a cell here (the design's own coordinates).</summary>
        public bool Has(int x, int z)
        {
            if (occupied == null)
            {
                occupied = new HashSet<IntVec3>();
                foreach (Cell c in cells)
                    occupied.Add(new IntVec3(c.x, 0, c.z));
            }
            return occupied.Contains(new IntVec3(x, 0, z));
        }

        /// <summary>Position across the ship, from 0 at one side.</summary>
        public int Across(int x, int z)
        {
            return AlongX ? z - minZ : x - minX;
        }

        public int Beam { get { return AlongX ? Height : Width; } }

        /// <summary>Whether a cell of the design belongs to a piece.</summary>
        public bool In(SliceSpec s, int x, int z)
        {
            int a = Along(x, z), c = Across(x, z);
            return a >= s.bpFrom && a <= s.bpTo && c >= s.bpLo && c <= (s.bpHi < 0 ? Beam - 1 : s.bpHi);
        }

        public int CellsIn(SliceSpec s)
        {
            int n = 0;
            foreach (Cell c in cells)
                if (In(s, c.x, c.z))
                    n++;
            return n;
        }

        /// <summary>
        /// What a cut just before <paramref name="at"/> goes through, along the ship or across it, counting only
        /// from..to the other way: machines most of all, then how much hull. The cheapest cuts are at its necks.
        /// </summary>
        float CutCost(bool across, int at, int from, int to)
        {
            float cost = 0f;
            foreach (Cell c in cells)
            {
                int p = across ? Across(c.x, c.z) : Along(c.x, c.z), q = across ? Along(c.x, c.z) : Across(c.x, c.z);
                if (q < from || q > to)
                    continue;
                if (p == at)
                    cost += across ? 1f : 0.3f;
                if (Math.Abs(p - at) > 8)
                    continue;
                foreach (Building b in c.buildings)
                {
                    ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(b.def);
                    if (def == null || (def.size.x == 1 && def.size.z == 1))
                        continue;
                    CellRect r = Footprint(c, b, def);
                    int lo = across ? Across(r.minX, r.minZ) : Along(r.minX, r.minZ), hi = across ? Across(r.maxX, r.maxZ) : Along(r.maxX, r.maxZ);
                    if (lo < at && at <= hi)
                        cost += 6f;
                }
            }
            return cost;
        }

        int BestCut(bool across, int target, int lo, int hi, int reach, int from, int to)
        {
            int best = Mathf.Max(lo, Mathf.Min(target, hi));
            float cost = float.MaxValue;
            for (int a = Math.Max(lo, target - reach); a <= Math.Min(hi, target + reach); a++)
            {
                float c = CutCost(across, a, from, to) + Math.Abs(a - target);
                if (c < cost)
                {
                    cost = c;
                    best = a;
                }
            }
            return best;
        }

        /// <summary>
        /// The whole ship broken into pieces: across its length into bands, and each wide band again into its middle
        /// and its sides. With a <paramref name="mainLength"/>, one band of about that length is where the biggest
        /// piece comes from: <paramref name="main"/> is its index (-1 if none was asked for).
        /// </summary>
        public List<SliceSpec> Break(int mainLength, IntRange bandLength, out int main)
        {
            const int WidestWhole = 22, SideBySide = 16, Smallest = 14;
            main = -1;
            int len = Length;
            List<IntVec3> bands = new List<IntVec3>();   // from, whether the main one, to (exclusive)
            int start = 0, end = 0;
            if (mainLength > 0)
            {
                mainLength = Math.Min(mainLength, len);
                start = Rand.RangeInclusive(0, len - mainLength);
                if (start < 6)
                    start = 0;
                else if (len - (start + mainLength) < 6)
                    start = len - mainLength;
                if (start > 0)
                    start = BestCut(false, start, 1, len - 1, 4, 0, Beam - 1);
                end = start + mainLength >= len ? len : BestCut(false, start + mainLength, Math.Min(len, start + 6), len, 4, 0, Beam - 1);
            }
            Bands(bands, 0, start, bandLength);
            if (end > start)
                bands.Add(new IntVec3(start, 1, end));
            Bands(bands, end, len, bandLength);

            List<SliceSpec> pieces = new List<SliceSpec>();
            int mainCells = 0;
            foreach (IntVec3 band in bands)
            {
                int from = band.x, to = band.z - 1, lo = int.MaxValue, hi = -1;
                foreach (Cell c in cells)
                {
                    int a = Along(c.x, c.z);
                    if (a < from || a > to)
                        continue;
                    lo = Math.Min(lo, Across(c.x, c.z));
                    hi = Math.Max(hi, Across(c.x, c.z));
                }
                if (hi < 0)
                    continue;
                int width = hi - lo + 1, n = width > WidestWhole ? Mathf.CeilToInt(width / (float)SideBySide) : 1, at = lo;
                for (int i = 1; i <= n; i++)
                {
                    int next = i == n ? hi + 1 : BestCut(true, lo + width * i / n, at + 4, hi - 3, 5, from, to);
                    SliceSpec s = Piece(from, to, at, next - 1);
                    at = next;
                    if (s == null)
                        continue;
                    int size = CellsIn(s);
                    if (size < Smallest)
                        continue;   // nothing left of it by the time it's down
                    if (band.y == 1 && size > mainCells)
                    {
                        mainCells = size;
                        main = pieces.Count;
                    }
                    pieces.Add(s);
                }
            }
            return pieces;
        }

        void Bands(List<IntVec3> bands, int from, int to, IntRange length)
        {
            while (from < to)
            {
                int n = Math.Max(5, length.RandomInRange);
                int next = from + n >= to - 4 ? to : BestCut(false, from + n, from + 5, to - 4, 4, 0, Beam - 1);
                bands.Add(new IntVec3(from, 0, next));
                from = next;
            }
        }

        /// <summary>The piece within these limits, drawn in to what is really there (null if nothing is).</summary>
        SliceSpec Piece(int from, int to, int lo, int hi)
        {
            int a0 = int.MaxValue, a1 = -1, c0 = int.MaxValue, c1 = -1;
            foreach (Cell c in cells)
            {
                int a = Along(c.x, c.z), k = Across(c.x, c.z);
                if (a < from || a > to || k < lo || k > hi)
                    continue;
                a0 = Math.Min(a0, a);
                a1 = Math.Max(a1, a);
                c0 = Math.Min(c0, k);
                c1 = Math.Max(c1, k);
            }
            if (a1 < 0)
                return null;
            SliceSpec s = new SliceSpec();
            s.blueprint = id;
            s.label = label;
            s.bpFrom = a0;
            s.bpTo = a1;
            s.bpLo = c0;
            s.bpHi = c1;
            s.tornBow = a0 > 0;
            s.tornStern = a1 < Length - 1;
            s.flipped = Rand.Bool;
            s.frameCount = Math.Max(1, (a1 - a0 + 1) / 10);
            return s;
        }

        /// <summary>Whether the hull was torn here: more of the ship goes on past this cell, but not in this piece.</summary>
        public bool Torn(SliceSpec s, int x, int z)
        {
            for (int i = 1; i <= 2; i++)
                foreach (IntVec3 d in GenAdj.CardinalDirections)
                {
                    int nx = x + d.x * i, nz = z + d.z * i;
                    if (Has(nx, nz) && !In(s, nx, nz))
                        return true;
                }
            return false;
        }

        /// <summary>Caskets and beds in a piece (null: in the whole ship).</summary>
        public int Berths(SliceSpec s)
        {
            int n = 0;
            foreach (Cell c in cells)
            {
                if (s != null && !In(s, c.x, c.z))
                    continue;
                foreach (Building b in c.buildings)
                    if (b.def.Contains("Casket") || b.def.Contains("Bed") || b.def.Contains("Sleep"))
                        n++;
            }
            return n;
        }

        public bool HasPilotSeat(SliceSpec s)
        {
            foreach (Cell c in cells)
            {
                if (s != null && !In(s, c.x, c.z))
                    continue;
                foreach (Building b in c.buildings)
                    if (CrashReasons.IsPilotSeat(b.def))
                        return true;
            }
            return false;
        }

        /// <summary>The size of a piece, lying with its length east-west or (turned) north-south.</summary>
        public IntVec2 SliceSize(SliceSpec s, bool turned)
        {
            int along = s.bpTo - s.bpFrom + 1, across = (s.bpHi < 0 ? Beam - 1 : s.bpHi) - s.bpLo + 1;
            return turned ? new IntVec2(across, along) : new IntVec2(along, across);
        }
    }

    /// <summary>Lands a piece of a blueprint ship: deck, roof and fittings as designed, then broken by the crash.</summary>
    public static class BlueprintLanding
    {
        public static void Land(Map map, IntVec3 center, SliceSpec slice, bool turned, Faction shipFaction, bool sendLetter)
        {
            BlueprintShip ship = BlueprintShip.Named(slice.blueprint);
            if (ship == null)
                return;
            int firstNew = CrashReasons.Mark(map);
            int from = slice.bpFrom, to = slice.bpTo;
            IntVec2 size = ship.SliceSize(slice, turned);
            IntVec3 origin = new IntVec3(center.x - size.x / 2, 0, center.z - size.z / 2);
            // Laid east-west along its length, then turned a quarter if it lies north-south, and maybe end for end.
            int quarter = (ship.AlongX ? 0 : 1) + (turned ? 1 : 0) + (slice.flipped ? 2 : 0);
            List<Thing> spawned = new List<Thing>();
            List<IntVec3> floor = new List<IntVec3>();
            HashSet<IntVec3> torn = new HashSet<IntVec3>();
            CellRect area = new CellRect(origin.x, origin.z, size.x, size.z);

            // Clear the ground the piece comes down on.
            foreach (BlueprintShip.Cell c in ship.cells)
            {
                if (!ship.In(slice, c.x, c.z))
                    continue;
                IntVec3 w = World(ship, c.x, c.z, slice, quarter, origin);
                if (!w.InBounds(map))
                    continue;
                List<Thing> things = new List<Thing>(w.GetThingList(map));
                foreach (Thing t in things)
                {
                    if (t is Pawn || t.Destroyed)
                        continue;
                    if (t.def.category == ThingCategory.Plant || t.def.category == ThingCategory.Filth
                        || (t.def.category == ThingCategory.Building && t.Faction != Faction.OfPlayer)
                        || (t.def.thingCategories != null && t.def.thingCategories.Contains(ThingCategoryDefOf.Chunks)))
                        t.Destroy(DestroyMode.Vanish);
                }
                bool cutEdge = ship.Torn(slice, c.x, c.z);
                if (cutEdge)
                    torn.Add(w);
                if (!ModuleLanding.Holds(map, w))
                    continue;   // over deep water: that part sank
                TerrainDef found = c.foundation.NullOrEmpty() ? null : DefDatabase<TerrainDef>.GetNamedSilentFail(c.foundation);
                if (found != null && map.terrainGrid.FoundationAt(w) == null && map.terrainGrid.UnderTerrainAt(w) == null)
                    map.terrainGrid.SetTerrain(w, found);
                TerrainDef top = c.floor.NullOrEmpty() ? null : DefDatabase<TerrainDef>.GetNamedSilentFail(c.floor);
                if (top != null && Rand.Chance(0.85f))
                    map.terrainGrid.SetTerrain(w, top);
                RoofDef roof = c.roof.NullOrEmpty() ? null : DefDatabase<RoofDef>.GetNamedSilentFail(c.roof);
                RoofDef here = w.GetRoof(map);
                if (roof != null && (here == null || !here.isThickRoof) && Rand.Chance(cutEdge ? 0.2f : 0.75f))
                    map.roofGrid.SetRoof(w, roof);
                floor.Add(w);
            }

            // The fittings, as designed, then knocked about.
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            foreach (BlueprintShip.Cell c in ship.cells)
            {
                foreach (BlueprintShip.Building b in c.buildings)
                {
                    ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(b.def);
                    if (def == null || def.category != ThingCategory.Building)
                        continue;
                    CellRect rect = BlueprintShip.Footprint(c, b, def);
                    if (!ship.In(slice, rect.CenterCell.x, rect.CenterCell.z))
                        continue;
                    IntVec3 p0 = World(ship, rect.minX, rect.minZ, slice, quarter, origin);
                    IntVec3 p1 = World(ship, rect.maxX, rect.maxZ, slice, quarter, origin);
                    CellRect wr = CellRect.FromLimits(Math.Min(p0.x, p1.x), Math.Min(p0.z, p1.z), Math.Max(p0.x, p1.x), Math.Max(p0.z, p1.z));
                    Rot4 rot = Facing(def, b.rot, quarter);
                    bool fits = true;
                    foreach (IntVec3 x in wr)
                        if (!x.InBounds(map) || !ModuleLanding.Holds(map, x))
                            fits = false;
                    if (!fits)
                        continue;
                    bool onTear = false;
                    foreach (IntVec3 x in wr)
                        if (torn.Contains(x))
                            onTear = true;
                    // Lost in the crash: more of it where the ship was torn apart.
                    if (Rand.Chance(CrashSettings.Chance(onTear ? 0.55f : (def.passability == Traversability.Impassable && def.size.x == 1 ? 0.08f : 0.12f))))
                    {
                        if (slag != null && Rand.Chance(0.4f))
                        {
                            IntVec3 at = wr.RandomCell;
                            if (at.Standable(map))
                                GenSpawn.Spawn(ThingMaker.MakeThing(slag), at, map);
                        }
                        continue;
                    }
                    ThingDef stuff = null;
                    if (def.MadeFromStuff)
                    {
                        stuff = b.stuff.NullOrEmpty() ? null : DefDatabase<ThingDef>.GetNamedSilentFail(b.stuff);
                        if (stuff == null || !stuff.IsStuff)
                            stuff = GenStuff.DefaultStuffFor(def);
                    }
                    Thing t;
                    try
                    {
                        t = ThingMaker.MakeThing(def, stuff);
                        IntVec3 pos = PositionFor(wr, rot, def.size);
                        if (!GenSpawn.CanSpawnAt(def, pos, map, rot, true))
                            continue;
                        t = GenSpawn.Spawn(t, pos, map, rot, WipeMode.VanishOrMoveAside);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[Crash Landing Expansion] Couldn't place " + def.defName + " from " + ship.label + ": " + e.Message);
                        continue;
                    }
                    if (t.def.useHitPoints)
                        t.HitPoints = Mathf.Max(1, Mathf.RoundToInt(t.MaxHitPoints * Mathf.Lerp(1f, Rand.Range(0.25f, 0.9f), CrashSettings.Damage)));
                    ThingWithComps tw = t as ThingWithComps;
                    if (tw != null)
                    {
                        CompRefuelable fuel = tw.GetComp<CompRefuelable>();
                        if (fuel != null)
                            fuel.Refuel(fuel.Props.fuelCapacity * Rand.Range(0.05f, 0.4f));
                    }
                    spawned.Add(t);
                }
            }

            // The torn ends: hull ripped away, deck torn up, slag and fire.
            foreach (IntVec3 w in torn)
            {
                if (!w.InBounds(map))
                    continue;
                Building e = w.GetEdifice(map);
                if (e != null && e.def.passability == Traversability.Impassable && e.def.size.x == 1 && e.def.size.z == 1 && Rand.Chance(CrashSettings.Chance(0.6f)))
                    e.Destroy(DestroyMode.Vanish);
                if (w.GetEdifice(map) == null && Rand.Chance(CrashSettings.Chance(0.3f)))
                    SectionHull.Clear(map, w);
                if (slag != null && w.GetEdifice(map) == null && w.Standable(map) && Rand.Chance(0.12f))
                    GenSpawn.Spawn(ThingMaker.MakeThing(slag), w, map);
                if (Rand.Chance(CrashSettings.Chance(0.05f)))
                    FireUtility.TryStartFireIn(w, map, Rand.Range(0.3f, 0.8f), null);
            }

            // Whoever was aboard: sleepers in its caskets (the colonists, in the main impact), crew in its beds.
            List<IntVec3> open = new List<IntVec3>();
            foreach (IntVec3 w in floor)
                if (w.InBounds(map) && w.Standable(map))
                    open.Add(w);
            List<Thing> lookAt = new List<Thing>();
            bool caskets = false, beds = false;
            foreach (Thing t in spawned)
            {
                if (t.Destroyed) continue;
                if (t is Building_CryptosleepCasket) caskets = true;
                else if (t is Building_Bed) beds = true;
            }
            CrewManifest.TakeStranded(slice, ModuleContentsMaker.Starting != null);
            CrewManifest.Begin(slice, 0);
            try
            {
                if (open.Count > 0)
                {
                    if (caskets || ModuleContentsMaker.Starting != null)
                        ModuleContentsMaker.Cryptosleep(map, spawned, open, lookAt, shipFaction, null);
                    if (CrewMaker.Quota.HasValue ? CrewMaker.Quota.Value > 0 : beds && Rand.Chance(0.6f))
                        ModuleContentsMaker.Habitat(map, spawned, open, lookAt, shipFaction);
                }
            }
            finally
            {
                CrewManifest.End();
            }
            Aboard(map, slice, open, area, lookAt, shipFaction);

            LooseItems.Tidy(map, area, firstNew);
            CrashReasons.Apply(map, area.ExpandedBy(1), firstNew);
            foreach (IntVec3 c in area.ExpandedBy(6).ClipInsideMap(map))
                if (c.Fogged(map))
                    map.fogGrid.Unfog(c);

            if (!sendLetter)
                return;
            string label = ship.label;
            if (spawned.Count > 0 && lookAt.Count == 0)
                lookAt.Add(spawned.RandomElement());
            LookTargets targets = lookAt.Count > 0 ? new LookTargets(lookAt) : new LookTargets(new TargetInfo(center, map));
            string sizeLabel = (to - from + 1) >= ship.Length / 2 ? "CLE_SectionHuge" : "CLE_SectionLarge";
            Find.LetterStack.ReceiveLetter("CLE_SectionLabel".Translate(label.CapitalizeFirst()),
                "CLE_BlueprintText".Translate(sizeLabel.Translate(), label), LetterDefOf.ThreatBig, targets);
        }

        /// <summary>What else a piece carries whatever its shape: people with no quarters, and the flight recorder.</summary>
        public static void Aboard(Map map, SliceSpec slice, List<IntVec3> floor, CellRect area, List<Thing> lookAt, Faction shipFaction)
        {
            if (slice.spare > 0 && floor.Count > 0)
            {
                CrewMaker.Quota = slice.spare;
                try
                {
                    ModuleContentsMaker.Habitat(map, new List<Thing>(), floor, lookAt, shipFaction);
                }
                finally
                {
                    CrewMaker.Quota = null;
                }
            }
            if (slice.recorder)
                CompUseEffect_FlightRecorder.Place(map, area);
        }

        /// <summary>
        /// A cell of the design, where it lies: the piece laid along x, turned by <paramref name="quarter"/>
        /// quarter turns, its south-west corner at <paramref name="origin"/>.
        /// </summary>
        static IntVec3 World(BlueprintShip ship, int x, int z, SliceSpec slice, int quarter, IntVec3 origin)
        {
            // Into the piece's own frame: (along, across) from its corner, with the design's long axis along x.
            int lx = x - ship.minX, lz = z - ship.minZ;
            int w = ship.Width, h = ship.Height;
            // Turn the whole design so its length runs east-west (a quarter turn if it ran north-south)...
            int q = ((quarter % 4) + 4) % 4;
            int rx = lx, rz = lz, rw = w, rh = h;
            for (int i = 0; i < q; i++)
            {
                int nx = rz, nz = rw - 1 - rx;
                rx = nx;
                rz = nz;
                int t = rw;
                rw = rh;
                rh = t;
            }
            // ...then keep only the piece: its cells' offset from the piece's first cell along the length.
            // The piece starts where 'from' lands after turning; find that by turning its corner the same way.
            int from = slice.bpFrom, to = slice.bpTo, lo = slice.bpLo, hi = slice.bpHi < 0 ? ship.Beam - 1 : slice.bpHi;
            int fx = ship.AlongX ? from : lo, fz = ship.AlongX ? lo : from;
            int tx = ship.AlongX ? to : hi, tz = ship.AlongX ? hi : to;
            int ax = fx, az = fz, bx = tx, bz = tz, aw = w, ah = h;
            for (int i = 0; i < q; i++)
            {
                int n1 = az, n2 = aw - 1 - ax;
                ax = n1; az = n2;
                int m1 = bz, m2 = aw - 1 - bx;
                bx = m1; bz = m2;
                int t = aw;
                aw = ah;
                ah = t;
            }
            int ox = Math.Min(ax, bx), oz = Math.Min(az, bz);
            return origin + new IntVec3(rx - ox, 0, rz - oz);
        }

        /// <summary>
        /// The way a fitting faces once its ship is turned. A building the game never turns has one picture, drawn
        /// from one side: it stays upright, as it does when a gravship lands turned. Only one that is longer than it
        /// is wide has to follow a quarter turn, to fit where it stood.
        /// </summary>
        public static Rot4 Facing(ThingDef def, int designRot, int quarter)
        {
            if (!def.rotatable && (def.size.x == def.size.z || quarter % 2 == 0))
                return def.defaultPlacingRot;
            return new Rot4((designRot + quarter) % 4);
        }

        static IntVec3 PositionFor(CellRect rect, Rot4 rot, IntVec2 size)
        {
            IntVec3 c = rect.CenterCell;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    IntVec3 p = new IntVec3(c.x + dx, 0, c.z + dz);
                    CellRect r = GenAdj.OccupiedRect(p, rot, size);
                    if (r.minX == rect.minX && r.minZ == rect.minZ && r.maxX == rect.maxX && r.maxZ == rect.maxZ)
                        return p;
                }
            }
            return c;
        }
    }
}
