using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    public class ShipModuleOption
    {
        public string module;      // an IncidentDef with a ModuleCrashExtension
        public float weight = 1f;
        public int limit = -1;
    }

    /// <summary>A kind of ship, as the modules a large section of it is made of.</summary>
    public class ShipTypeDef : Def
    {
        public List<ShipModuleOption> modules = new List<ShipModuleOption>();
        /// <summary>If set, the ship only crashes when this module exists (its mod is active), and always has one.</summary>
        public string signature;
        public float selectionWeight = 1f;

        public IncidentDef Module(string name)
        {
            IncidentDef def = name.NullOrEmpty() ? null : DefDatabase<IncidentDef>.GetNamedSilentFail(name);
            return def != null && def.HasModExtension<ModuleCrashExtension>() ? def : null;
        }

        public bool Available
        {
            get
            {
                if (!signature.NullOrEmpty() && Module(signature) == null)
                    return false;
                int n = 0;
                foreach (ShipModuleOption o in modules)
                    if (Module(o.module) != null)
                        n++;
                return n >= 2;
            }
        }

        public List<IncidentDef> PickModules(int count)
        {
            List<IncidentDef> picked = new List<IncidentDef>();
            Dictionary<ShipModuleOption, int> used = new Dictionary<ShipModuleOption, int>();
            if (!signature.NullOrEmpty())
            {
                picked.Add(Module(signature));
                foreach (ShipModuleOption o in modules)
                    if (o.module == signature)
                        used[o] = 1;
            }
            while (picked.Count < count)
            {
                List<ShipModuleOption> open = modules.FindAll(delegate (ShipModuleOption o)
                {
                    int u;
                    used.TryGetValue(o, out u);
                    return Module(o.module) != null && (o.limit < 0 || u < o.limit);
                });
                if (open.Count == 0)
                    break;
                ShipModuleOption pick = open.RandomElementByWeight(delegate (ShipModuleOption o) { return o.weight; });
                int n;
                used.TryGetValue(pick, out n);
                used[pick] = n + 1;
                picked.Add(Module(pick.module));
            }
            return picked;
        }
    }

    public class SectionCrashExtension : DefModExtension
    {
        public ThingDef skyfaller;
        public IntRange moduleCount = new IntRange(4, 4);
        public string sizeLabel;     // translation key: "a large section", "a huge section"
        /// <summary>Always this kind of ship (a ShipTypeDef), instead of one picked at random.</summary>
        public string shipType;
    }

    /// <summary>
    /// A whole section of a ship: several modules either side of a corridor, all from one kind of ship (a colony
    /// transport's habitats and cryptosleep bays, a prison ship's cells and armory...). With Odyssey it lands as
    /// one structure, corridor and airlock included; without it, its modules land as wreckage side by side.
    /// </summary>
    public class IncidentWorker_SectionCrash : IncidentWorker
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            SectionCrashExtension ext = def.GetModExtension<SectionCrashExtension>();
            if (map == null || ext == null || ext.skyfaller == null)
                return false;
            ShipTypeDef type = ext.shipType.NullOrEmpty() ? null : DefDatabase<ShipTypeDef>.GetNamedSilentFail(ext.shipType);
            if (type == null || !type.Available)
            {
                // A ship type with no selection weight only crashes when asked for by name.
                List<ShipTypeDef> types = DefDatabase<ShipTypeDef>.AllDefsListForReading.FindAll(delegate (ShipTypeDef t) { return t.Available && t.selectionWeight > 0f; });
                if (types.Count == 0)
                    return false;
                type = types.RandomElementByWeight(delegate (ShipTypeDef t) { return t.selectionWeight; });
            }
            List<IncidentDef> modules = type.PickModules(ext.moduleCount.RandomInRange);
            if (modules.Count == 0)
                return false;
            SectionLayout layout = SectionLayout.Make(modules);
            IntVec3 cell;
            bool turned;
            if (!ModuleLanding.TryFindSectionSite(map, parms.spawnCenter, layout.size, out cell, out turned))
                return false;
            SectionSkyfaller faller = (SectionSkyfaller)SkyfallerMaker.MakeSkyfaller(ext.skyfaller, ThingDefOf.ShipChunk);
            faller.shipType = type;
            faller.modules = modules;
            faller.sizeLabel = ext.sizeLabel;
            faller.shipFaction = parms.faction;
            faller.kind = ShipStyle.Current;
            faller.turned = turned;
            GenSpawn.Spawn(faller, cell, map);
            return true;
        }
    }

    public class SectionSkyfaller : Skyfaller
    {
        public ShipTypeDef shipType;
        public List<IncidentDef> modules = new List<IncidentDef>();
        public string sizeLabel;
        public Faction shipFaction;
        public ShipKind kind = ShipKind.Random;
        /// <summary>The game's start (Colony Ship's main impact): the colonists ride down in it, landing in its first bay.</summary>
        public bool carriesStart;
        public int injury = 20;
        /// <summary>Lies north-south, its corridor turned to fit the ground.</summary>
        public bool turned;
        IntVec2? footprint;

        IntVec2 Footprint
        {
            get
            {
                if (footprint == null)
                    footprint = modules.Count > 0 ? SectionLayout.Make(modules, turned).size : new IntVec2(9, 9);
                return footprint.Value;
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            CrashFall.Draw(drawLoc, Position, Footprint, angle, TimeInAnimation, thingIDNumber);
        }

        protected override void Tick()
        {
            base.Tick();
            if (Spawned && !hasImpacted)
                CrashFall.Trail(DrawPos, Map, Footprint, ageTicks);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref carriesStart, "carriesStart", false);
            Scribe_Values.Look(ref injury, "injury", 20);
            Scribe_Values.Look(ref turned, "turned", false);
            Scribe_Values.Look(ref kind, "kind", ShipKind.Random);
            Scribe_Defs.Look(ref shipType, "shipType");
            Scribe_Collections.Look(ref modules, "modules", LookMode.Def);
            Scribe_Values.Look(ref sizeLabel, "sizeLabel");
            Scribe_References.Look(ref shipFaction, "shipFaction");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && modules == null)
                modules = new List<IncidentDef>();
        }

        protected override void SpawnThings()
        {
            innerContainer.ClearAndDestroyContents();
        }

        protected override void Impact()
        {
            Map map = Map;
            IntVec3 cell = Position;
            ModuleContentsMaker.StartingCrew crew = carriesStart ? StartImpact.TakeCrew(innerContainer, injury) : null;
            base.Impact();
            if (map == null || modules.Count == 0)
                return;
            IntVec2 size = Footprint;
            CrashFall.Impact(map, new CellRect(cell.x - size.x / 2, cell.z - size.z / 2, size.x, size.z));
            ShipStyle.Override = kind == ShipKind.Random ? (ShipKind?)null : kind;
            ModuleContentsMaker.Starting = crew;
            try
            {
                SectionLanding.Land(map, cell, shipType, modules, sizeLabel, shipFaction, crew == null, turned);
            }
            finally
            {
                ShipStyle.Override = null;
                StartImpact.SetDownLeftovers(map, cell);
            }
        }
    }

    /// <summary>
    /// Where each module goes: alternately above and below a corridor three cells wide that runs east-west, doors
    /// facing the corridor. Coordinates are relative to the section's south-west corner.
    /// </summary>
    public class SectionLayout
    {
        public IntVec2 size;
        public int corridorSouth;   // hull row south of the corridor
        public int corridorNorth;   // hull row north of the corridor
        public List<CellRect> rects = new List<CellRect>();
        public List<Rot4> rots = new List<Rot4>();
        /// <summary>Turned a quarter clockwise: the corridor runs north-south, the modules either side of it.</summary>
        public bool turned;
        /// <summary>Length of the corridor, end to end, and its two hull lines (in the east-west layout).</summary>
        public int length;

        public static IntVec2 ModuleSize(IncidentDef module)
        {
            ModuleCrashExtension ext = module.GetModExtension<ModuleCrashExtension>();
            return ext != null ? ext.size : new IntVec2(7, 7);
        }

        public static SectionLayout Make(List<IncidentDef> modules)
        {
            return Make(modules, false);
        }

        /// <summary>
        /// A cell of the east-west layout, (x along the corridor, z across it), where it lies in this layout: the
        /// same, or turned a quarter clockwise.
        /// </summary>
        public IntVec3 Local(int x, int z)
        {
            return turned ? new IntVec3(z, 0, length - 1 - x) : new IntVec3(x, 0, z);
        }

        public static SectionLayout Make(List<IncidentDef> modules, bool turned)
        {
            SectionLayout l = new SectionLayout();
            // Sides chosen to keep the two rows the same length, so the hull runs straight (the first module,
            // the colonists' bay at the start, is always on the north side).
            bool[] north = new bool[modules.Count];
            int nLen = 0, sLen = 0;
            for (int i = 0; i < modules.Count; i++)
            {
                int w = ModuleSize(modules[i]).x;
                north[i] = i == 0 || nLen <= sLen;
                if (north[i])
                    nLen += w;
                else
                    sLen += w;
            }
            int southWidth = 0, northWidth = 0, southDepth = 0, northDepth = 0;
            for (int i = 0; i < modules.Count; i++)
            {
                IntVec2 s = ModuleSize(modules[i]);
                if (north[i])
                {
                    northWidth += s.x;
                    northDepth = Math.Max(northDepth, s.z);
                }
                else
                {
                    southWidth += s.x;
                    southDepth = Math.Max(southDepth, s.z);
                }
            }
            int width = Math.Max(northWidth, southWidth) + 2;
            l.corridorSouth = southDepth > 0 ? southDepth - 1 : 0;
            l.corridorNorth = l.corridorSouth + 4;
            l.size = new IntVec2(width, l.corridorNorth + Math.Max(northDepth, 1));
            int nx = 1, sx = 1;
            for (int i = 0; i < modules.Count; i++)
            {
                IntVec2 s = ModuleSize(modules[i]);
                if (north[i])
                {
                    // North of the corridor, door (on the module's south wall) on the corridor's north wall.
                    l.rects.Add(new CellRect(nx, l.corridorNorth, s.x, s.z));
                    l.rots.Add(Rot4.North);
                    nx += s.x;
                }
                else
                {
                    // South of the corridor, turned round so its door is on the corridor's south wall.
                    l.rects.Add(new CellRect(sx, l.corridorSouth - s.z + 1, s.x, s.z));
                    l.rots.Add(Rot4.South);
                    sx += s.x;
                }
            }
            l.length = l.size.x;
            if (turned)
            {
                // A quarter turn clockwise: what was north is east, and every module turns with it.
                l.turned = true;
                for (int i = 0; i < l.rects.Count; i++)
                {
                    CellRect r = l.rects[i];
                    l.rects[i] = new CellRect(r.minZ, l.length - 1 - r.maxX, r.Height, r.Width);
                    l.rots[i] = l.rots[i].Rotated(RotationDirection.Clockwise);
                }
                l.size = new IntVec2(l.size.z, l.size.x);
            }
            return l;
        }
    }

    public static class SectionLanding
    {
        public static void Land(Map map, IntVec3 center, ShipTypeDef type, List<IncidentDef> modules, string sizeLabel, Faction shipFaction)
        {
            Land(map, center, type, modules, sizeLabel, shipFaction, true);
        }

        public static void Land(Map map, IntVec3 center, ShipTypeDef type, List<IncidentDef> modules, string sizeLabel, Faction shipFaction, bool sendLetter)
        {
            Land(map, center, type, modules, sizeLabel, shipFaction, sendLetter, false);
        }

        /// <param name="turned">Lies north-south (see <see cref="SectionLayout.turned"/>).</param>
        public static void Land(Map map, IntVec3 center, ShipTypeDef type, List<IncidentDef> modules, string sizeLabel, Faction shipFaction, bool sendLetter, bool turned)
        {
            SectionLayout layout = SectionLayout.Make(modules, turned);
            IntVec3 origin = new IntVec3(center.x - layout.size.x / 2, 0, center.z - layout.size.z / 2);
            bool structure = ModsConfig.OdysseyActive;
            List<Thing> lookAt = new List<Thing>();
            List<string> landed = new List<string>();

            for (int i = 0; i < modules.Count; i++)
            {
                CellRect rect = layout.rects[i].MovedBy(origin.ToIntVec2);
                Rot4 rot = layout.rots[i];
                IntVec3 pos = PositionFor(rect, rot, SectionLayout.ModuleSize(modules[i]));
                if (!pos.InBounds(map))
                    continue;
                if (ModuleLanding.LandModule(modules[i], map, pos, rot, shipFaction, lookAt, false, true))
                {
                    ModuleCrashExtension ext = modules[i].GetModExtension<ModuleCrashExtension>();
                    if (ext != null && !ext.letterLabel.NullOrEmpty())
                        landed.Add(ext.letterLabel.Translate());
                }
            }

            if (structure)
            {
                BuildCorridor(map, origin, layout);
                HashSet<IntVec3> corridor = new HashSet<IntVec3>();
                for (int x = 0; x < layout.length; x++)
                    for (int z = layout.corridorSouth; z <= layout.corridorNorth; z++)
                        corridor.Add(origin + layout.Local(x, z));
                List<CellRect> rects = new List<CellRect>();
                foreach (CellRect r in layout.rects)
                    rects.Add(r.MovedBy(origin.ToIntVec2));
                CellRect area = new CellRect(origin.x, origin.z, layout.size.x, layout.size.z);
                SectionHull.Smooth(map, area, rects, layout.rots, corridor);
                SectionHull.OuterDoors(map, area.ExpandedBy(1));
            }
            Debris(map, new CellRect(origin.x, origin.z, layout.size.x, layout.size.z));
            // Seen coming down: nothing of it is hidden in fog.
            foreach (IntVec3 c in new CellRect(origin.x - 6, origin.z - 6, layout.size.x + 12, layout.size.z + 12).ClipInsideMap(map))
            {
                if (c.Fogged(map))
                    map.fogGrid.Unfog(c);
            }

            if (landed.Count == 0 || !sendLetter)
                return;
            StringBuilder list = new StringBuilder();
            foreach (string s in landed)
                list.Append("\n  - ").Append(s);
            string size = sizeLabel.NullOrEmpty() ? "CLE_SectionLarge".Translate().ToString() : sizeLabel.Translate().ToString();
            string typeLabel = type != null ? type.label : "ship";
            LookTargets targets = lookAt.Count > 0 ? new LookTargets(lookAt) : new LookTargets(new TargetInfo(center, map));
            Find.LetterStack.ReceiveLetter("CLE_SectionLabel".Translate(typeLabel.CapitalizeFirst()),
                "CLE_SectionText".Translate(size, typeLabel, list.ToString()), LetterDefOf.ThreatBig, targets);
        }

        /// <summary>The spawn position that puts a module of this size, turned this way, exactly on the rect.</summary>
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

        /// <summary>The corridor: deck, hull wherever no module wall or door already stands, airlocks at both ends.</summary>
        static void BuildCorridor(Map map, IntVec3 origin, SectionLayout layout)
        {
            TerrainDef deck = DefDatabase<TerrainDef>.GetNamedSilentFail("Substructure");
            ThingDef hull = DefDatabase<ThingDef>.GetNamedSilentFail("GravshipHull");
            if (deck == null || hull == null)
                return;
            int x1 = layout.length - 1;
            List<IntVec3> cells = new List<IntVec3>();
            List<Thing> built = new List<Thing>();
            for (int x = 0; x <= x1; x++)
            {
                for (int z = layout.corridorSouth; z <= layout.corridorNorth; z++)
                {
                    IntVec3 c = origin + layout.Local(x, z);
                    if (!c.InBounds(map) || !ModuleLanding.Holds(map, c))
                        continue;   // over deep water: that stretch of corridor sank
                    if (!c.GetTerrain(map).IsSubstructure)
                        map.terrainGrid.SetTerrain(c, deck);
                    cells.Add(c);
                    bool wall = x == 0 || x == x1 || z == layout.corridorSouth || z == layout.corridorNorth;
                    bool airlock = (x == 0 || x == x1) && z == layout.corridorSouth + 2;
                    if (!wall || c.GetEdifice(map) != null)
                        continue;
                    if (airlock)
                    {
                        built.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.Steel), c, map));
                        continue;
                    }
                    if (Rand.Chance(0.12f))
                        continue;   // torn away
                    Thing w = ThingMaker.MakeThing(hull, ThingDefOf.Steel);
                    w.HitPoints = Mathf.Max(1, Mathf.RoundToInt(w.MaxHitPoints * Rand.Range(0.3f, 0.9f)));
                    built.Add(GenSpawn.Spawn(w, c, map));
                }
            }
            // In a Save Our Ship 2 ship, its hull, airlocks and hull wreckage instead of a gravship's.
            ShipStyle.Restyle(built, map);
            ShipStyle.Plate(cells, map);
            for (int i = 0; i < 4; i++)
            {
                IntVec3 c = origin + layout.Local(Rand.RangeInclusive(1, x1 - 1), layout.corridorSouth + Rand.RangeInclusive(1, 3));
                if (c.InBounds(map))
                    FireUtility.TryStartFireIn(c, map, Rand.Range(0.3f, 0.8f), null);
            }
        }

        static readonly string[] VgeDebris =
        {
            "VQEA_DestroyedSmallThruster", "VQEA_DestroyedLargeThruster", "VQEA_DestroyedSmallAstrofuelTank",
            "VQEA_DestroyedSmallOxygenTank", "VGE_DestroyedLargeOxygenTank", "VGE_DestroyedAstrofuelGenerator",
            "VGE_DestroyedSmallElectricThruster", "VGE_DestroyedLargeElectricThruster"
        };

        /// <summary>A debris field around the section: hull chunks and slag thrown clear on impact.</summary>
        static void Debris(Map map, CellRect rect)
        {
            CellRect around = rect.ExpandedBy(4).ClipInsideMap(map);
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            int chunks = Rand.RangeInclusive(3, 6), slags = Rand.RangeInclusive(6, 12);
            for (int i = 0; i < chunks + slags; i++)
            {
                IntVec3 c = around.RandomCell;
                if (rect.Contains(c) || !c.Standable(map))
                    continue;
                if (i < chunks)
                {
                    // With Vanilla Gravship Expanded, some of the debris is recognisable: wrecked thrusters and tanks.
                    ThingDef def = ThingDefOf.ShipChunk;
                    if (Rand.Chance(0.5f))
                    {
                        // Wreckage of the same kind of ship: Vanilla Gravship Expanded's for a gravship,
                        // Save Our Ship 2's salvage for one of its ships.
                        ThingDef wreck = DefDatabase<ThingDef>.GetNamedSilentFail(ShipStyle.SosActive ? "ShipChunkSalvage" : VgeDebris.RandomElement());
                        if (wreck != null)
                            def = wreck;
                    }
                    if (GenSpawn.CanSpawnAt(def, c, map, Rot4.North))
                        GenSpawn.Spawn(ThingMaker.MakeThing(def), c, map);
                }
                else if (slag != null)
                {
                    GenPlace.TryPlaceThing(ThingMaker.MakeThing(slag), c, map, ThingPlaceMode.Near);
                }
            }
        }
    }
}
