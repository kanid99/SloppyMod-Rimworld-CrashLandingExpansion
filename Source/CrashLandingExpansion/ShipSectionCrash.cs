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
        /// <summary>A slice of a ship design (see <see cref="ShipDesignDef"/>); else <see cref="modules"/> laid out as one section.</summary>
        public SliceSpec slice;
        IntVec2? footprint;

        SliceSpec Spec
        {
            get { return slice ?? SliceSpec.Balanced(modules); }
        }

        IntVec2 Footprint
        {
            get
            {
                if (footprint == null)
                    footprint = !Spec.Empty ? Spec.Size(turned) : new IntVec2(9, 9);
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
            Scribe_Deep.Look(ref slice, "slice");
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
            IntVec2 size = Footprint;
            if (!Spec.Empty)
                Crushed.Under(map, new CellRect(cell.x - size.x / 2, cell.z - size.z / 2, size.x, size.z));
            base.Impact();
            if (map == null || Spec.Empty)
                return;
            CrashFall.Impact(map, new CellRect(cell.x - size.x / 2, cell.z - size.z / 2, size.x, size.z));
            ShipStyle.Override = kind == ShipKind.Random ? (ShipKind?)null : kind;
            ModuleContentsMaker.Starting = crew;
            try
            {
                string label = slice != null ? slice.label : (shipType != null ? shipType.label : null);
                CrewMaker.Override = slice != null && slice.passengers >= 0 ? (PassengerType?)slice.passengers : null;
                // Not the colony's people: once they're down, the survivors ask to join it.
                List<Pawn> aboard = slice != null && !slice.enemy && shipFaction != Faction.OfPlayer ? new List<Pawn>() : null;
                CrewMaker.Landed = aboard;
                try
                {
                    if (slice != null && !slice.blueprint.NullOrEmpty())
                        BlueprintLanding.Land(map, cell, slice, turned, shipFaction, crew == null);
                    else
                        SectionLanding.Land(map, cell, label, Spec, sizeLabel, shipFaction, crew == null, turned);
                }
                finally
                {
                    CrewMaker.Override = null;
                    CrewMaker.Landed = null;
                }
                if (aboard != null)
                    Letter_LifeboatJoin.Offer(aboard, map, label);
                // One of our own ship's pieces: salvagers may come for it, and it may have a weapons locker in it.
                if (slice != null && !slice.enemy && slice.passengers < 0)
                {
                    Salvagers.Wreck(map, new CellRect(cell.x - size.x / 2, cell.z - size.z / 2, size.x, size.z));
                    WeaponsLocker.Landed(map, new CellRect(cell.x - size.x / 2, cell.z - size.z / 2, size.x, size.z));
                }
            }
            finally
            {
                ShipStyle.Override = null;
                StartImpact.SetDownLeftovers(map, cell);
            }
        }
    }

    /// <summary>
    /// Where each module goes: either side of a corridor three cells wide that runs east-west, doors facing the
    /// corridor; a ship design's bow and stern compartments at its two ends. Coordinates are relative to the
    /// section's south-west corner.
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
        /// <summary>Length of the whole layout along the corridor (in the east-west layout).</summary>
        public int length;
        /// <summary>The corridor's two end walls, along its length (in the east-west layout).</summary>
        public int corridorX0, corridorX1;
        /// <summary>The body's outer hull lines either side (in the east-west layout).</summary>
        public int bodyZ0, bodyZ1;
        /// <summary>The body (corridor and the modules either side), without the bow and stern compartments.</summary>
        public CellRect body;
        public List<int> sides = new List<int>();
        public bool tornBow, tornStern;

        public static IntVec2 ModuleSize(IncidentDef module)
        {
            ModuleCrashExtension ext = module.GetModExtension<ModuleCrashExtension>();
            return ext != null ? ext.size : new IntVec2(7, 7);
        }

        public static SectionLayout Make(List<IncidentDef> modules)
        {
            return Make(SliceSpec.Balanced(modules), false);
        }

        public static SectionLayout Make(List<IncidentDef> modules, bool turned)
        {
            return Make(SliceSpec.Balanced(modules), turned);
        }

        /// <summary>
        /// A cell of the east-west layout, (x along the corridor, z across it), where it lies in this layout: the
        /// same, or turned a quarter clockwise.
        /// </summary>
        public IntVec3 Local(int x, int z)
        {
            return turned ? new IntVec3(z, 0, length - 1 - x) : new IntVec3(x, 0, z);
        }

        public bool HasCap(int side)
        {
            return sides.Contains(side);
        }

        public static SectionLayout Make(SliceSpec spec, bool turned)
        {
            SectionLayout l = new SectionLayout();
            int n = spec.modules.Count;
            l.sides = new List<int>(spec.sides);
            l.tornBow = spec.tornBow;
            l.tornStern = spec.tornStern;
            List<int> order = new List<int>();
            Dictionary<int, int> nW = new Dictionary<int, int>(), sW = new Dictionary<int, int>();
            int northDepth = 0, southDepth = 0, bowI = -1, sternI = -1;
            for (int i = 0; i < n; i++)
            {
                IntVec2 s = ModuleSize(spec.modules[i]);
                int side = spec.sides[i], f = spec.frames[i];
                if (side == SliceSpec.Bow) { bowI = i; continue; }
                if (side == SliceSpec.Stern) { sternI = i; continue; }
                if (!order.Contains(f))
                {
                    order.Add(f);
                    nW[f] = 0;
                    sW[f] = 0;
                }
                if (side == SliceSpec.North)
                {
                    nW[f] += s.x;
                    northDepth = Math.Max(northDepth, s.z);
                }
                else
                {
                    sW[f] += s.x;
                    southDepth = Math.Max(southDepth, s.z);
                }
            }
            int cs = southDepth > 0 ? southDepth - 1 : 0;
            int cn = cs + 4;
            int x0 = bowI >= 0 ? ModuleSize(spec.modules[bowI]).z : 0;
            Dictionary<int, int> fx = new Dictionary<int, int>();
            int x = x0 + 1;
            foreach (int f in order)
            {
                fx[f] = x;
                x += Math.Max(nW[f], sW[f]);
            }
            int x1 = x;
            int sternW = sternI >= 0 ? ModuleSize(spec.modules[sternI]).z : 0;
            int length = x1 + 1 + sternW;
            Dictionary<int, int> nUsed = new Dictionary<int, int>(), sUsed = new Dictionary<int, int>();
            CellRect[] rects = new CellRect[n];
            Rot4[] rots = new Rot4[n];
            for (int i = 0; i < n; i++)
            {
                IntVec2 s = ModuleSize(spec.modules[i]);
                int side = spec.sides[i], f = spec.frames[i];
                if (side == SliceSpec.Bow)
                {
                    // Facing out of the bow, its door on the corridor's end.
                    rects[i] = new CellRect(0, cs + 2 - s.x / 2, s.z, s.x);
                    rots[i] = Rot4.West;
                }
                else if (side == SliceSpec.Stern)
                {
                    // Facing out of the stern: an engine's thrusters point aft.
                    rects[i] = new CellRect(x1 + 1, cs + 2 - s.x / 2, s.z, s.x);
                    rots[i] = Rot4.East;
                }
                else if (side == SliceSpec.North)
                {
                    // North of the corridor, door (on the module's south wall) on the corridor's north wall.
                    int used;
                    nUsed.TryGetValue(f, out used);
                    rects[i] = new CellRect(fx[f] + used, cn, s.x, s.z);
                    rots[i] = Rot4.North;
                    nUsed[f] = used + s.x;
                }
                else
                {
                    // South of the corridor, turned round so its door is on the corridor's south wall.
                    int used;
                    sUsed.TryGetValue(f, out used);
                    rects[i] = new CellRect(fx[f] + used, cs - s.z + 1, s.x, s.z);
                    rots[i] = Rot4.South;
                    sUsed[f] = used + s.x;
                }
            }
            int bz0 = southDepth > 0 ? cs - southDepth + 1 : cs;
            int bz1 = northDepth > 0 ? cn + northDepth - 1 : cn;
            int minZ = bz0;
            foreach (CellRect r in rects)
                minZ = Math.Min(minZ, r.minZ);
            int shift = -minZ;
            int maxZ = bz1 + shift;
            for (int i = 0; i < n; i++)
            {
                rects[i] = rects[i].MovedBy(new IntVec2(0, shift));
                maxZ = Math.Max(maxZ, rects[i].maxZ);
            }
            l.corridorSouth = cs + shift;
            l.corridorNorth = cn + shift;
            l.bodyZ0 = bz0 + shift;
            l.bodyZ1 = bz1 + shift;
            l.corridorX0 = x0;
            l.corridorX1 = x1;
            l.length = length;
            l.size = new IntVec2(length, maxZ + 1);
            l.body = new CellRect(x0, l.bodyZ0, x1 - x0 + 1, l.bodyZ1 - l.bodyZ0 + 1);
            l.rects = new List<CellRect>(rects);
            l.rots = new List<Rot4>(rots);
            if (turned)
            {
                // A quarter turn clockwise: what was north is east, and every module turns with it.
                l.turned = true;
                for (int i = 0; i < l.rects.Count; i++)
                {
                    l.rects[i] = Turn(l.rects[i], length);
                    l.rots[i] = l.rots[i].Rotated(RotationDirection.Clockwise);
                }
                l.body = Turn(l.body, length);
                l.size = new IntVec2(l.size.z, l.size.x);
            }
            return l;
        }

        static CellRect Turn(CellRect r, int length)
        {
            return new CellRect(r.minZ, length - 1 - r.maxX, r.Height, r.Width);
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
            Land(map, center, type != null ? type.label : null, SliceSpec.Balanced(modules), sizeLabel, shipFaction, sendLetter, turned);
        }

        public static void Land(Map map, IntVec3 center, string typeLabel, SliceSpec slice, string sizeLabel, Faction shipFaction, bool sendLetter, bool turned)
        {
            int firstNew = CrashReasons.Mark(map);
            CrewManifest.TakeStranded(slice, ModuleContentsMaker.Starting != null);
            List<IncidentDef> modules = slice.modules;
            SectionLayout layout = SectionLayout.Make(slice, turned);
            IntVec3 origin = new IntVec3(center.x - layout.size.x / 2, 0, center.z - layout.size.z / 2);
            bool structure = ModsConfig.OdysseyActive;
            HashSet<IntVec3> before = new HashSet<IntVec3>(HullFittings.Deck(map, new CellRect(origin.x, origin.z, layout.size.x, layout.size.z).ExpandedBy(1)));
            List<Thing> lookAt = new List<Thing>();
            List<string> landed = new List<string>();

            for (int i = 0; i < modules.Count; i++)
            {
                CellRect rect = layout.rects[i].MovedBy(origin.ToIntVec2);
                Rot4 rot = layout.rots[i];
                IntVec3 pos = PositionFor(rect, rot, SectionLayout.ModuleSize(modules[i]));
                CrewManifest.Begin(slice, i);
                bool down;
                try
                {
                    down = pos.InBounds(map) && ModuleLanding.LandModule(modules[i], map, pos, rot, shipFaction, lookAt, false, true);
                }
                finally
                {
                    CrewManifest.End();
                }
                if (down)
                {
                    ModuleCrashExtension ext = modules[i].GetModExtension<ModuleCrashExtension>();
                    if (ext != null && !ext.letterLabel.NullOrEmpty())
                        landed.Add(ext.letterLabel.Translate());
                }
            }

            CellRect area = new CellRect(origin.x, origin.z, layout.size.x, layout.size.z);
            if (structure)
            {
                BuildCorridor(map, origin, layout);
                HashSet<IntVec3> corridor = new HashSet<IntVec3>();
                for (int x = layout.corridorX0; x <= layout.corridorX1; x++)
                    for (int z = layout.corridorSouth; z <= layout.corridorNorth; z++)
                        corridor.Add(origin + layout.Local(x, z));
                List<CellRect> sideRects = new List<CellRect>(), caps = new List<CellRect>();
                List<Rot4> sideRots = new List<Rot4>();
                for (int i = 0; i < layout.rects.Count; i++)
                {
                    CellRect r = layout.rects[i].MovedBy(origin.ToIntVec2);
                    if (layout.sides[i] == SliceSpec.Bow || layout.sides[i] == SliceSpec.Stern)
                    {
                        caps.Add(r);
                    }
                    else
                    {
                        sideRects.Add(r);
                        sideRots.Add(layout.rots[i]);
                    }
                }
                // Where it was cut from the rest of the ship, the corners stay square: they're torn, not shaped.
                HashSet<IntVec3> square = new HashSet<IntVec3>();
                if (layout.tornBow)
                {
                    square.Add(origin + layout.Local(layout.corridorX0, layout.bodyZ0));
                    square.Add(origin + layout.Local(layout.corridorX0, layout.bodyZ1));
                }
                if (layout.tornStern)
                {
                    square.Add(origin + layout.Local(layout.corridorX1, layout.bodyZ0));
                    square.Add(origin + layout.Local(layout.corridorX1, layout.bodyZ1));
                }
                SectionHull.Smooth(map, layout.body.MovedBy(origin.ToIntVec2), caps, sideRects, sideRots, corridor, square);
                if (layout.HasCap(SliceSpec.Bow))
                    OpenToCap(map, origin, layout, layout.corridorX0, -1);
                if (layout.HasCap(SliceSpec.Stern))
                    OpenToCap(map, origin, layout, layout.corridorX1, 1);
                if (layout.tornBow)
                    Tear(map, origin, layout, layout.corridorX0, 1);
                if (layout.tornStern)
                    Tear(map, origin, layout, layout.corridorX1, -1);
                SectionHull.OuterDoors(map, area.ExpandedBy(1));
                if (slice.enemy)
                {
                    Faction aggressor = shipFaction != null && shipFaction.HostileTo(Faction.OfPlayer) ? shipFaction
                        : (GameComponent_CrashBattle.Get != null ? GameComponent_CrashBattle.Get.LiveAggressor : null);
                    HostileCrew.ClaimDoors(map, area.ExpandedBy(1).ClipInsideMap(map), aggressor);
                }
            }
            Debris(map, area);
            List<IntVec3> open = new List<IntVec3>();
            foreach (IntVec3 c in area.ClipInsideMap(map))
                if (c.Standable(map) && SectionHull.IsDeck(map, c))
                    open.Add(c);
            BlueprintLanding.Aboard(map, slice, open, area, lookAt, shipFaction);
            LooseItems.Tidy(map, area, firstNew);
            // Its own deck only: a piece it landed against has its roof, or the holes in it, already.
            List<IntVec3> mine = HullFittings.Deck(map, area.ExpandedBy(1));
            mine.RemoveAll(delegate (IntVec3 c) { return before.Contains(c); });
            if (structure)
                HullFittings.Wire(map, mine);
            CrashReasons.Apply(map, area.ExpandedBy(1), firstNew);
            if (structure)
                HullFittings.Roof(map, mine);
            // Seen coming down: nothing of it is hidden in fog.
            foreach (IntVec3 c in area.ExpandedBy(6).ClipInsideMap(map))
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
            string label = typeLabel.NullOrEmpty() ? "ship" : typeLabel;
            LookTargets targets = lookAt.Count > 0 ? new LookTargets(lookAt) : new LookTargets(new TargetInfo(center, map));
            Find.LetterStack.ReceiveLetter("CLE_SectionLabel".Translate(label.CapitalizeFirst()),
                "CLE_SectionText".Translate(size, label, list.ToString()), LetterDefOf.ThreatBig, targets);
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

        /// <summary>The corridor runs straight into the bow or stern compartment: its end wall opened, a door through.</summary>
        static void OpenToCap(Map map, IntVec3 origin, SectionLayout layout, int xEnd, int outward)
        {
            int z = layout.corridorSouth + 2;
            IntVec3 end = origin + layout.Local(xEnd, z);
            IntVec3 beyond = origin + layout.Local(xEnd + outward, z);
            if (!end.InBounds(map) || !beyond.InBounds(map))
                return;
            Building b = end.GetEdifice(map);
            if (b != null && (SectionHull.IsHull(b) || b is Building_Door))
                b.Destroy(DestroyMode.Vanish);
            Building wall = beyond.GetEdifice(map);
            if (wall != null && SectionHull.IsHull(wall))
            {
                wall.Destroy(DestroyMode.Vanish);
                List<Thing> door = new List<Thing>();
                door.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.Steel), beyond, map));
                ShipStyle.Restyle(door, map);
            }
        }

        /// <summary>
        /// The end where this slice was torn from the rest of the ship: the hull there mostly gone, the deck ripped
        /// away in places, rooms open to the outside, slag and wreckage strewn about.
        /// </summary>
        static void Tear(Map map, IntVec3 origin, SectionLayout layout, int xEnd, int inward)
        {
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            for (int z = layout.bodyZ0; z <= layout.bodyZ1; z++)
            {
                for (int k = -1; k <= 1; k++)
                {
                    IntVec3 c = origin + layout.Local(xEnd + inward * k, z);
                    if (!c.InBounds(map))
                        continue;
                    if (k >= 0)
                    {
                        Building b = c.GetEdifice(map);
                        if (b != null && (SectionHull.IsHull(b) || b is Building_Door) && Rand.Chance(CrashSettings.Chance(k == 0 ? 0.7f : 0.3f)))
                            b.Destroy(DestroyMode.Vanish);
                        if (k == 0 && c.GetEdifice(map) == null && Rand.Chance(CrashSettings.Chance(0.35f)))
                            SectionHull.Clear(map, c);
                    }
                    float slagChance = k < 0 ? 0.25f : 0.12f;
                    if (slag != null && c.GetEdifice(map) == null && c.Standable(map) && Rand.Chance(slagChance))
                        GenSpawn.Spawn(ThingMaker.MakeThing(slag), c, map);
                }
            }
            for (int i = 0; i < CrashSettings.Count(2); i++)
            {
                IntVec3 c = origin + layout.Local(xEnd + inward * Rand.RangeInclusive(0, 2), Rand.RangeInclusive(layout.bodyZ0, layout.bodyZ1));
                if (c.InBounds(map))
                    FireUtility.TryStartFireIn(c, map, Rand.Range(0.3f, 0.8f), null);
            }
        }

        /// <summary>
        /// The corridor: deck, hull wherever no module wall or door already stands, airlocks at any end that is the
        /// ship's own (not torn off, not leading into the bow or stern compartment).
        /// </summary>
        static void BuildCorridor(Map map, IntVec3 origin, SectionLayout layout)
        {
            TerrainDef deck = DefDatabase<TerrainDef>.GetNamedSilentFail("Substructure");
            ThingDef hull = DefDatabase<ThingDef>.GetNamedSilentFail("GravshipHull");
            if (deck == null || hull == null)
                return;
            int x0 = layout.corridorX0, x1 = layout.corridorX1;
            bool lock0 = !layout.tornBow && !layout.HasCap(SliceSpec.Bow);
            bool lock1 = !layout.tornStern && !layout.HasCap(SliceSpec.Stern);
            List<IntVec3> cells = new List<IntVec3>();
            List<Thing> built = new List<Thing>();
            for (int x = x0; x <= x1; x++)
            {
                for (int z = layout.corridorSouth; z <= layout.corridorNorth; z++)
                {
                    IntVec3 c = origin + layout.Local(x, z);
                    if (!c.InBounds(map) || !ModuleLanding.Holds(map, c))
                        continue;   // over deep water: that stretch of corridor sank
                    // Not where a deck is already laid (a module's wall row, plated in a Save Our Ship 2 ship).
                    if (map.terrainGrid.FoundationAt(c) == null && map.terrainGrid.UnderTerrainAt(c) == null && !c.GetTerrain(map).IsSubstructure)
                        map.terrainGrid.SetTerrain(c, deck);
                    cells.Add(c);
                    bool wall = x == x0 || x == x1 || z == layout.corridorSouth || z == layout.corridorNorth;
                    bool airlock = ((x == x0 && lock0) || (x == x1 && lock1)) && z == layout.corridorSouth + 2;
                    if (!wall || c.GetEdifice(map) != null)
                        continue;
                    if (airlock)
                    {
                        built.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.Steel), c, map));
                        continue;
                    }
                    if (Rand.Chance(CrashSettings.Chance(0.12f)))
                        continue;   // torn away
                    Thing w = ThingMaker.MakeThing(hull, ThingDefOf.Steel);
                    w.HitPoints = Mathf.Max(1, Mathf.RoundToInt(w.MaxHitPoints * Rand.Range(0.3f, 0.9f)));
                    built.Add(GenSpawn.Spawn(w, c, map));
                }
            }
            // In a Save Our Ship 2 ship, its hull, airlocks and hull wreckage instead of a gravship's.
            ShipStyle.Restyle(built, map);
            ShipStyle.Plate(cells, map);
            for (int i = 0; i < CrashSettings.Count(4); i++)
            {
                IntVec3 c = origin + layout.Local(Rand.RangeInclusive(x0 + 1, x1 - 1), layout.corridorSouth + Rand.RangeInclusive(1, 3));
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
