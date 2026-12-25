using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace CrashLandingExpansion
{
    /// <summary>
    /// The ship's lifeboat: the smallest working craft of its kind (a gravship, or a Save Our Ship 2 ship), fitted
    /// for eight. It comes down under power and lands whole, with anyone from nobody to twelve aboard: more than
    /// eight, and the ones without a bunk are hurt in the landing.
    /// </summary>
    public static class Lifeboat
    {
        public const int Seats = 8, MaxAboard = 12;

        /// <summary>The craft's footprint, bow north: hull, plus the engines under the stern.</summary>
        public static IntVec2 Size
        {
            get { return new IntVec2(9, 9); }
        }

        struct Part
        {
            public string def;
            public string stuff;
            public int x, z, w, h;
            public Rot4 rot;
            public Part(string def, string stuff, int x, int z, int w, int h, Rot4 rot)
            {
                this.def = def; this.stuff = stuff; this.x = x; this.z = z; this.w = w; this.h = h; this.rot = rot;
            }
        }

        /// <summary>
        /// Builds the lifeboat with its south-west corner (bow north) at <paramref name="origin"/>, turned by
        /// <paramref name="rot"/>. Returns its free floor, where the people aboard stand.
        /// </summary>
        public static List<IntVec3> Build(Map map, IntVec3 origin, Rot4 rot, Faction owner, List<Thing> built)
        {
            bool sos = ShipStyle.SosActive && DefDatabase<ThingDef>.GetNamedSilentFail("Ship_Beam") != null;
            // A small boat: a 9 by 7 hull, its engines (for show: it won't fly again) under the stern.
            IntVec2 size = new IntVec2(9, 9);
            int wall0 = 2, wallTop = size.z - 1;
            List<Part> parts = new List<Part>();
            if (sos)
            {
                parts.Add(new Part("CLE_LifeboatRocket", null, 2, 0, 1, 2, Rot4.North));
                parts.Add(new Part("CLE_LifeboatRocket", null, 6, 0, 1, 2, Rot4.North));
                parts.Add(new Part("CLE_ShipDeadPilotSeat", null, 3, 7, 3, 1, Rot4.North));
            }
            else
            {
                parts.Add(new Part("SmallThruster", null, 2, 0, 1, 2, Rot4.South));
                parts.Add(new Part("SmallThruster", null, 6, 0, 1, 2, Rot4.South));
                parts.Add(new Part("PilotConsole", null, 3, 6, 3, 2, Rot4.North));
            }
            // Bunks for eight in the four corners, a shelf of meals and a medical kit between them.
            parts.Add(new Part("BedrollDouble", "Cloth", 1, 6, 2, 2, Rot4.North));
            parts.Add(new Part("BedrollDouble", "Cloth", 6, 6, 2, 2, Rot4.North));
            parts.Add(new Part("BedrollDouble", "Cloth", 1, 3, 2, 2, Rot4.South));
            parts.Add(new Part("BedrollDouble", "Cloth", 6, 3, 2, 2, Rot4.South));
            parts.Add(new Part("Shelf", "Steel", 3, 3, 2, 1, Rot4.South));
            parts.Add(new Part("ShelfSmall", "Steel", 5, 3, 1, 1, Rot4.South));
            IntVec3 door = new IntVec3(0, 0, 5);

            // Clear the ground: plants, rocks and debris under it are crushed.
            List<IntVec3> cells = new List<IntVec3>();
            for (int x = 0; x < size.x; x++)
                for (int z = 0; z < size.z; z++)
                    cells.Add(At(origin, rot, size, x, z));
            foreach (IntVec3 c in cells)
            {
                if (!c.InBounds(map))
                    continue;
                List<Thing> things = new List<Thing>(c.GetThingList(map));
                foreach (Thing t in things)
                {
                    if (t is Pawn || t.Destroyed)
                        continue;
                    if (t.def.category == ThingCategory.Plant || t.def.category == ThingCategory.Building || t.def.category == ThingCategory.Filth || (t.def.thingCategories != null && t.def.thingCategories.Contains(ThingCategoryDefOf.Chunks)))
                        t.Destroy(DestroyMode.Vanish);
                }
                RoofDef roof = c.GetRoof(map);
                if (roof != null && !roof.isThickRoof)
                    map.roofGrid.SetRoof(c, null);
            }

            // The deck: substructure under a gravship, hull plating inside a Save Our Ship 2 ship.
            TerrainDef sub = DefDatabase<TerrainDef>.GetNamedSilentFail("Substructure");
            ThingDef tile = DefDatabase<ThingDef>.GetNamedSilentFail("ShipHullTile");
            for (int x = 0; x < size.x; x++)
            {
                for (int z = 0; z < size.z; z++)
                {
                    IntVec3 c = At(origin, rot, size, x, z);
                    if (!c.InBounds(map))
                        continue;
                    bool hullBox = z >= wall0;
                    if (!sos)
                    {
                        if (sub != null && map.terrainGrid.FoundationAt(c) == null && map.terrainGrid.UnderTerrainAt(c) == null)
                            map.terrainGrid.SetTerrain(c, sub);
                    }
                    else if (tile != null)
                    {
                        bool underEngine = z < wall0 && (x == 2 || x == 6);
                        bool inside = hullBox && x > 0 && x < size.x - 1 && z < wallTop;
                        if (inside || underEngine)
                            Spawn(map, tile, null, c, Rot4.North, owner, built);
                    }
                }
            }

            // The hull, with its airlock on the port side.
            ThingDef hull = DefDatabase<ThingDef>.GetNamedSilentFail(sos ? "Ship_Beam" : "GravshipHull");
            for (int x = 0; x < size.x; x++)
            {
                for (int z = wall0; z <= wallTop; z++)
                {
                    if (x != 0 && x != size.x - 1 && z != wall0 && z != wallTop)
                        continue;
                    IntVec3 c = At(origin, rot, size, x, z);
                    if (!c.InBounds(map))
                        continue;
                    if (x == door.x && z == door.z)
                    {
                        ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(sos ? "ShipAirlock" : "VGE_AirlockDoor") ?? ThingDefOf.Door;
                        Spawn(map, d, d.MadeFromStuff ? ThingDefOf.Steel : null, c, Rot4.North, owner, built);
                    }
                    else if (hull != null)
                    {
                        Spawn(map, hull, hull.MadeFromStuff ? ThingDefOf.Steel : null, c, Rot4.North, owner, built);
                    }
                }
            }

            foreach (Part p in parts)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(p.def);
                if (def == null)
                    continue;
                ThingDef stuff = def.MadeFromStuff ? (DefDatabase<ThingDef>.GetNamedSilentFail(p.stuff ?? "Steel") ?? GenStuff.DefaultStuffFor(def)) : null;
                CellRect local = new CellRect(p.x, p.z, p.w, p.h);
                CellRect world = Turn(local, origin, rot, size);
                Rot4 r = BlueprintLanding.Facing(def, p.rot.AsInt, rot.AsInt);
                IntVec3 pos = PositionFor(world, r, def.size);
                if (!pos.InBounds(map))
                    continue;
                Thing t = Spawn(map, def, stuff, pos, r, owner, built);
                Fuel(t);
            }

            // Provisions for eight: survival meals for a fortnight on the shelves, a medical kit.
            List<IntVec3> floor = new List<IntVec3>();
            for (int x = 1; x < size.x - 1; x++)
            {
                for (int z = wall0 + 1; z < wallTop; z++)
                {
                    IntVec3 c = At(origin, rot, size, x, z);
                    if (c.InBounds(map) && c.Standable(map) && c.GetEdifice(map) == null)
                        floor.Add(c);
                }
            }
            foreach (Thing t in built)
            {
                Building_Storage shelf = t as Building_Storage;
                if (shelf == null)
                    continue;
                ThingDef what = t.def.size.x > 1 ? ThingDefOf.MealSurvivalPack : ThingDefOf.MedicineIndustrial;
                int count = what == ThingDefOf.MealSurvivalPack ? Seats * 14 : Seats;
                while (count > 0)
                {
                    Thing stack = ThingMaker.MakeThing(what);
                    stack.stackCount = Math.Min(count, what.stackLimit);
                    count -= stack.stackCount;
                    GenPlace.TryPlaceThing(stack, t.Position, map, ThingPlaceMode.Near);
                }
            }
            map.mapDrawer.MapMeshDirty(origin, MapMeshFlagDefOf.Things);
            return floor;
        }

        static void Fuel(Thing t)
        {
            ThingWithComps tw = t as ThingWithComps;
            if (tw == null)
                return;
            CompRefuelable fuel = tw.GetComp<CompRefuelable>();
            if (fuel != null && fuel.Fuel < fuel.Props.fuelCapacity)
                fuel.Refuel(fuel.Props.fuelCapacity - fuel.Fuel);
            CompPowerBattery battery = tw.GetComp<CompPowerBattery>();
            if (battery != null)
                battery.AddEnergy(battery.Props.storedEnergyMax);
        }

        static Thing Spawn(Map map, ThingDef def, ThingDef stuff, IntVec3 c, Rot4 rot, Faction owner, List<Thing> built)
        {
            Thing t = ThingMaker.MakeThing(def, stuff);
            if (owner != null && def.CanHaveFaction)
                t.SetFaction(owner);
            Thing s = GenSpawn.Spawn(t, c, map, rot, WipeMode.VanishOrMoveAside);
            built.Add(s);
            return s;
        }

        /// <summary>A cell of the lifeboat laid out bow north, where it lies turned by <paramref name="rot"/>.</summary>
        static IntVec3 At(IntVec3 origin, Rot4 rot, IntVec2 size, int x, int z)
        {
            switch (rot.AsInt)
            {
                case 1: return origin + new IntVec3(z, 0, size.x - 1 - x);              // bow east
                case 2: return origin + new IntVec3(size.x - 1 - x, 0, size.z - 1 - z); // bow south
                case 3: return origin + new IntVec3(size.z - 1 - z, 0, x);              // bow west
                default: return origin + new IntVec3(x, 0, z);
            }
        }

        static CellRect Turn(CellRect local, IntVec3 origin, Rot4 rot, IntVec2 size)
        {
            IntVec3 a = At(origin, rot, size, local.minX, local.minZ);
            IntVec3 b = At(origin, rot, size, local.maxX, local.maxZ);
            return CellRect.FromLimits(Math.Min(a.x, b.x), Math.Min(a.z, b.z), Math.Max(a.x, b.x), Math.Max(a.z, b.z));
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

        /// <summary>
        /// The people aboard: the first eight had bunks and straps and come through unhurt; the rest were thrown
        /// about in the landing.
        /// </summary>
        public static List<Pawn> Crew(Map map, List<IntVec3> floor, Faction shipFaction, int aboard)
        {
            List<Pawn> people = new List<Pawn>();
            if (aboard <= 0 || floor.Count == 0)
                return people;
            CrewMaker.Quota = aboard;
            try
            {
                people = CrewMaker.Generate(aboard, aboard, aboard, shipFaction);
            }
            finally
            {
                CrewMaker.Quota = null;
            }
            for (int i = 0; i < people.Count; i++)
            {
                Pawn p = people[i];
                if (i >= Seats)
                {
                    if (Rand.Chance(0.4f))
                        CrewMaker.Down(p, true);
                    CrewMaker.Hurt(p, Rand.RangeInclusive(2, 4), 10);
                    if (p.Dead)
                        continue;
                }
                CrewMaker.Spawn(p, floor[i % floor.Count], map);
            }
            people.RemoveAll(delegate (Pawn p) { return p.Dead || !p.Spawned; });
            return people;
        }
    }

    public class LifeboatExtension : DefModExtension
    {
        public ThingDef skyfaller;
    }

    /// <summary>The ship's lifeboat comes down somewhere it can land whole.</summary>
    public class IncidentWorker_Lifeboat : IncidentWorker
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            LifeboatExtension ext = def.GetModExtension<LifeboatExtension>();
            if (map == null || ext == null || ext.skyfaller == null)
                return false;
            GameComponent_ShipWreck wreck = GameComponent_ShipWreck.Get();
            int listed = wreck != null ? wreck.boatPeople : -1;
            if (wreck != null)
                wreck.boatPeople = -1;
            IntVec3 cell;
            if (!ModuleLanding.TryFindSite(map, parms.spawnCenter, Lifeboat.Size, out cell)
                && !ModuleLanding.TryFindSite(map, IntVec3.Invalid, Lifeboat.Size, out cell))
            {
                CrewManifest.Strand(listed);
                return false;
            }
            LifeboatSkyfaller faller = (LifeboatSkyfaller)SkyfallerMaker.MakeSkyfaller(ext.skyfaller);
            faller.shipFaction = parms.faction;
            faller.aboard = listed >= 0 ? listed : CrashSettings.People(Rand.RangeInclusive(0, Lifeboat.MaxAboard));
            faller.boatRot = Rot4.Random;
            faller.shipLabel = GameComponent_ShipWreck.Get() != null ? GameComponent_ShipWreck.Get().shipLabel : null;
            GenSpawn.Spawn(faller, cell, map);
            return true;
        }
    }

    public class LifeboatSkyfaller : Skyfaller
    {
        public Faction shipFaction;
        public int aboard;
        public Rot4 boatRot = Rot4.North;
        public string shipLabel;

        IntVec2 Footprint
        {
            get
            {
                IntVec2 s = Lifeboat.Size;
                return boatRot.IsHorizontal ? new IntVec2(s.z, s.x) : s;
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // Coming down level under its own engines: no tumble.
            CrashFall.Draw(drawLoc, Position, Footprint, 0f, TimeInAnimation, thingIDNumber, CrashFall.Art.Habitat);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref shipFaction, "shipFaction");
            Scribe_Values.Look(ref aboard, "aboard", 0);
            Scribe_Values.Look(ref boatRot, "boatRot", Rot4.North);
            Scribe_Values.Look(ref shipLabel, "shipLabel");
        }

        protected override void SpawnThings()
        {
            innerContainer.ClearAndDestroyContents();
        }

        protected override void Impact()
        {
            Map map = Map;
            IntVec3 cell = Position;
            base.Impact();
            if (map == null)
                return;
            IntVec2 size = Footprint;
            IntVec3 origin = new IntVec3(cell.x - size.x / 2, 0, cell.z - size.z / 2);
            CellRect rect = new CellRect(origin.x, origin.z, size.x, size.z);
            foreach (IntVec3 c in rect.ExpandedBy(4).ClipInsideMap(map))
            {
                if (c.Fogged(map))
                    map.fogGrid.Unfog(c);
            }
            for (int i = 0; i < 12; i++)
                FleckMaker.ThrowDustPuffThick(rect.RandomCell.ToVector3Shifted(), map, Rand.Range(1.5f, 3f), new Color(0.75f, 0.7f, 0.6f));
            Faction owner = shipFaction == Faction.OfPlayer ? Faction.OfPlayer : null;
            List<Thing> built = new List<Thing>();
            List<IntVec3> floor = Lifeboat.Build(map, origin, boatRot, owner, built);
            List<Pawn> people = Lifeboat.Crew(map, floor, shipFaction, aboard);

            string ship = shipLabel.NullOrEmpty() ? "ship" : shipLabel;
            string text;
            if (people.Count == 0)
                text = "CLE_LifeboatEmpty".Translate(ship);
            else if (aboard > Lifeboat.Seats)
                text = "CLE_LifeboatCrowded".Translate(ship, people.Count, aboard - Lifeboat.Seats);
            else
                text = "CLE_LifeboatCrew".Translate(ship, people.Count);
            text += "\n\n" + (owner == Faction.OfPlayer ? "CLE_LifeboatYours" : "CLE_LifeboatClaim").Translate();
            LookTargets look = people.Count > 0 ? new LookTargets(people) : new LookTargets(new TargetInfo(cell, map));
            Find.LetterStack.ReceiveLetter("CLE_LifeboatLabel".Translate(), text, LetterDefOf.PositiveEvent, look);
            if (people.Count > 0 && shipFaction != Faction.OfPlayer)
                Find.LetterStack.ReceiveLetter(new Letter_LifeboatJoin(people, map));
        }
    }

    /// <summary>
    /// The lifeboat's people weren't yours: they ask to join the colony. Refused, they set off on foot.
    /// </summary>
    public class Letter_LifeboatJoin : ChoiceLetter
    {
        public List<Pawn> people = new List<Pawn>();

        public Letter_LifeboatJoin()
        {
        }

        public Letter_LifeboatJoin(List<Pawn> people, Map map)
        {
            def = LetterDefOf.NeutralEvent;
            this.people = new List<Pawn>(people);
            Label = "CLE_LifeboatJoinLabel".Translate();
            Text = "CLE_LifeboatJoinText".Translate(people.Count);
            lookTargets = new LookTargets(people);
            ID = Find.UniqueIDsManager.GetNextLetterID();
        }

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly)
                {
                    yield return Option_Close;
                    yield break;
                }
                DiaOption accept = new DiaOption("CLE_LifeboatAccept".Translate());
                accept.action = delegate
                {
                    foreach (Pawn p in people)
                        if (p != null && !p.Dead && p.Faction != Faction.OfPlayer)
                            p.SetFaction(Faction.OfPlayer);
                    Find.LetterStack.RemoveLetter(this);
                };
                accept.resolveTree = true;
                yield return accept;
                DiaOption refuse = new DiaOption("CLE_LifeboatRefuse".Translate());
                refuse.action = delegate
                {
                    foreach (Pawn p in people)
                        SetOff(p);
                    Find.LetterStack.RemoveLetter(this);
                };
                refuse.resolveTree = true;
                yield return refuse;
                yield return Option_Postpone;
            }
        }

        /// <summary>A piece of the ship came down with people who aren't the colony's: those still alive ask to join.</summary>
        public static void Offer(List<Pawn> aboard, Map map, string ship)
        {
            List<Pawn> asking = new List<Pawn>();
            foreach (Pawn p in aboard)
                if (p != null && !p.Dead && !p.Destroyed && p.Faction == null && (p.Spawned || p.ParentHolder is Building_Casket))
                    asking.Add(p);
            if (asking.Count == 0)
                return;
            Letter_LifeboatJoin letter = new Letter_LifeboatJoin(asking, map);
            letter.Label = "CLE_SurvivorsJoinLabel".Translate();
            letter.Text = "CLE_SurvivorsJoinText".Translate(asking.Count, ship.NullOrEmpty() ? "ship" : ship);
            Find.LetterStack.ReceiveLetter(letter);
        }

        static void SetOff(Pawn p)
        {
            if (p == null || p.Dead || !p.Spawned || p.Downed || p.Faction == Faction.OfPlayer)
                return;
            IntVec3 edge;
            if (!RCellFinder.TryFindBestExitSpot(p, out edge, TraverseMode.ByPawn))
                return;
            Job job = JobMaker.MakeJob(JobDefOf.Goto, edge);
            job.exitMapOnArrival = true;
            job.locomotionUrgency = LocomotionUrgency.Walk;
            p.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref people, "people", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && people == null)
                people = new List<Pawn>();
        }
    }
}
