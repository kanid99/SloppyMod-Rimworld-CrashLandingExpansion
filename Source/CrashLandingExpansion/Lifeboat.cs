using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace CrashLandingExpansion
{
    /// <summary>
    /// The ship's lifeboat: a small craft fitted for eight. It comes down under power and lands whole, with anyone
    /// from nobody to twelve aboard: more than eight, and the ones without a couch are hurt in the landing.
    /// </summary>
    public static class Lifeboat
    {
        public const int Seats = 8, MaxAboard = 12;

        public static ThingDef Def
        {
            get { return DefDatabase<ThingDef>.GetNamedSilentFail("CLE_Lifeboat"); }
        }

        /// <summary>The room it needs to land, turned any way, its fins included.</summary>
        public static IntVec2 Size
        {
            get { return new IntVec2(7, 7); }
        }

        /// <summary>Sets the lifeboat down on <paramref name="at"/>, crushing the plants, rocks and debris under it.</summary>
        public static Building_Lifeboat Land(Map map, IntVec3 at, Rot4 rot, Faction owner)
        {
            return Land(Def, map, at, rot, owner);
        }

        public static Building_Lifeboat Land(ThingDef def, Map map, IntVec3 at, Rot4 rot, Faction owner)
        {
            if (def == null)
                return null;
            CellRect rect = GenAdj.OccupiedRect(at, rot, def.size);
            List<Pawn> under = new List<Pawn>();
            foreach (IntVec3 c in rect)
            {
                if (!c.InBounds(map))
                    return null;
                List<Thing> things = new List<Thing>(c.GetThingList(map));
                foreach (Thing t in things)
                {
                    Pawn p = t as Pawn;
                    if (p != null)
                        under.Add(p);
                    else if (!t.Destroyed && (t.def.category == ThingCategory.Plant || t.def.category == ThingCategory.Building || t.def.category == ThingCategory.Filth
                        || (t.def.thingCategories != null && t.def.thingCategories.Contains(ThingCategoryDefOf.Chunks))))
                        t.Destroy(DestroyMode.Vanish);
                }
                RoofDef roof = c.GetRoof(map);
                if (roof != null && !roof.isThickRoof)
                    map.roofGrid.SetRoof(c, null);
            }
            Building_Lifeboat boat = (Building_Lifeboat)ThingMaker.MakeThing(def);
            if (owner != null)
                boat.SetFaction(owner);
            GenSpawn.Spawn(boat, at, map, rot, WipeMode.VanishOrMoveAside);
            // Anyone under it got out of the way.
            foreach (Pawn p in under)
            {
                if (!p.Spawned)
                    continue;
                p.Position = boat.CellBeside();
                p.Notify_Teleported(true, false);
            }
            boat.Stock();
            return boat;
        }

        /// <summary>
        /// The people aboard: the first eight had couches and straps and come through unhurt; the rest were thrown
        /// about in the landing.
        /// </summary>
        public static List<Pawn> Crew(Faction shipFaction, int aboard)
        {
            List<Pawn> people = new List<Pawn>();
            if (aboard <= 0)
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
                }
            }
            people.RemoveAll(delegate (Pawn p) { return p.Dead; });
            return people;
        }
    }

    /// <summary>How the landed lifeboat looks with its hatch open.</summary>
    public class LifeboatHullExtension : DefModExtension
    {
        public GraphicData openGraphic;
        /// <summary>Where its engines' flames start: out to each side, behind the middle, off the ground; and how wide.</summary>
        public float flameSide = 1.11f, flameBack = 3.2f, flameLift = 0f, flameWidth = 2.4f;
    }

    /// <summary>
    /// The lifeboat on the ground. A moment after it lands the hatch opens and the people aboard climb out, one by
    /// one; its stores stay packed inside until a colonist unloads them or the hull is taken apart.
    /// </summary>
    public class Building_Lifeboat : Building, IThingHolder
    {
        const int OpensAfter = 150, Between = 45;

        protected ThingOwner<Thing> aboard;
        /// <summary>Everyone who came down in it.</summary>
        protected List<Pawn> people = new List<Pawn>();
        protected bool open;
        bool askToJoin;
        protected int nextTick = -1;

        public Building_Lifeboat()
        {
            aboard = new ThingOwner<Thing>(this, false);
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return aboard;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
        }

        public bool Open
        {
            get { return open; }
        }

        public int StoreCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < aboard.Count; i++)
                    if (!(aboard[i] is Pawn))
                        n++;
                return n;
            }
        }

        public override Graphic Graphic
        {
            get
            {
                LifeboatHullExtension ext = open ? def.GetModExtension<LifeboatHullExtension>() : null;
                return ext != null && ext.openGraphic != null ? ext.openGraphic.Graphic : base.Graphic;
            }
        }

        /// <summary>Provisions for eight: survival meals for a fortnight, medicine, rolled-up bedding.</summary>
        public virtual void Stock()
        {
            Pack(ThingDefOf.MealSurvivalPack, null, Lifeboat.Seats * 14);
            Pack(ThingDefOf.MedicineIndustrial, null, Lifeboat.Seats);
            ThingDef bed = DefDatabase<ThingDef>.GetNamedSilentFail("BedrollDouble");
            for (int i = 0; bed != null && bed.Minifiable && i < Lifeboat.Seats / 2; i++)
            {
                Thing roll = ThingMaker.MakeThing(bed, bed.MadeFromStuff ? ThingDefOf.Cloth : null);
                aboard.TryAdd(roll.MakeMinified(), false);
            }
        }

        void Pack(ThingDef what, ThingDef stuff, int count)
        {
            while (count > 0)
            {
                Thing stack = ThingMaker.MakeThing(what, stuff);
                stack.stackCount = Math.Min(count, what.stackLimit);
                count -= stack.stackCount;
                aboard.TryAdd(stack, false);
            }
        }

        public void Board(List<Pawn> crew, bool ask)
        {
            people = new List<Pawn>(crew);
            askToJoin = ask;
            foreach (Pawn p in crew)
                aboard.TryAdd(p, false);
            nextTick = Find.TickManager.TicksGame + OpensAfter;
        }

        /// <summary>A free cell next to the hull.</summary>
        public IntVec3 CellBeside()
        {
            List<IntVec3> free = new List<IntVec3>();
            foreach (IntVec3 c in GenAdj.CellsAdjacent8Way(this))
                if (c.InBounds(Map) && c.Standable(Map) && c.GetFirstPawn(Map) == null)
                    free.Add(c);
            if (free.Count > 0)
                return free.RandomElement();
            CellRect rect = this.OccupiedRect();
            IntVec3 found;
            if (CellFinder.TryFindRandomCellNear(Position, Map, 12, delegate (IntVec3 c) { return c.Standable(Map) && !rect.Contains(c); }, out found))
                return found;
            return CellFinder.RandomClosewalkCellNear(rect.ExpandedBy(1).RandomCell.ClampInsideMap(Map), Map, 12);
        }

        /// <summary>Where they step out.</summary>
        protected virtual IntVec3 CellOutside()
        {
            return CellBeside();
        }

        protected Pawn NextOut()
        {
            for (int i = 0; i < aboard.Count; i++)
            {
                Pawn p = aboard[i] as Pawn;
                if (p != null)
                    return p;
            }
            return null;
        }

        protected override void Tick()
        {
            base.Tick();
            if (nextTick < 0 || !Spawned || Find.TickManager.TicksGame < nextTick)
                return;
            nextTick = Find.TickManager.TicksGame + Between;
            if (!open)
            {
                open = true;
                DirtyMapMesh(Map);
                for (int i = 0; i < 4; i++)
                    FleckMaker.ThrowAirPuffUp(DrawPos, Map);
                return;
            }
            Pawn p = NextOut();
            if (p != null)
            {
                aboard.Remove(p);
                GenSpawn.Spawn(p, CellOutside(), Map);
                return;
            }
            nextTick = -1;
            AskToJoin();
        }

        /// <summary>Everyone aboard is out.</summary>
        protected virtual void AskToJoin()
        {
            if (!askToJoin)
                return;
            askToJoin = false;
            if (GameComponent_Survivors.Independent)
            {
                GameComponent_Survivors.Track(people);
                return;
            }
            List<Pawn> asking = new List<Pawn>();
            foreach (Pawn p in people)
                if (p != null && !p.Dead && !p.Destroyed && p.Faction != Faction.OfPlayer)
                    asking.Add(p);
            if (asking.Count > 0)
                Find.LetterStack.ReceiveLetter(new Letter_LifeboatJoin(asking, Map));
        }

        /// <summary>The stores are handed out beside whoever unloads them.</summary>
        public void Unload(IntVec3 at, Map map)
        {
            List<Thing> stores = new List<Thing>();
            for (int i = 0; i < aboard.Count; i++)
                if (!(aboard[i] is Pawn))
                    stores.Add(aboard[i]);
            foreach (Thing t in stores)
            {
                Thing dropped;
                aboard.TryDrop(t, at, map, ThingPlaceMode.Near, out dropped);
            }
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = Spawned ? Map : null;
            IntVec3 at = Position;
            if (map != null)
            {
                // Nobody is lost with it, however it goes.
                Pawn p;
                while ((p = NextOut()) != null)
                {
                    aboard.Remove(p);
                    GenSpawn.Spawn(p, CellBeside(), map);
                }
                AskToJoin();
            }
            base.Destroy(mode);
            if (map != null && mode != DestroyMode.Vanish)
                Unload(at, map);
            aboard.ClearAndDestroyContents();
        }

        protected virtual string Stocked
        {
            get { return "CLE_LifeboatStocked"; }
        }

        public override string GetInspectString()
        {
            string s = base.GetInspectString();
            string line = null;
            if (!open && nextTick >= 0)
                line = "CLE_LifeboatOpening".Translate();
            else if (StoreCount > 0)
                line = Stocked.Translate();
            if (line == null)
                return s;
            return s.NullOrEmpty() ? line : s + "\n" + line;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref aboard, "aboard", this);
            Scribe_Collections.Look(ref people, "people", LookMode.Reference);
            Scribe_Values.Look(ref open, "open", false);
            Scribe_Values.Look(ref askToJoin, "askToJoin", false);
            Scribe_Values.Look(ref nextTick, "nextTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && people == null)
                people = new List<Pawn>();
        }
    }

    /// <summary>A colonist takes the stores out of the lifeboat.</summary>
    public class CompUseEffect_UnloadLifeboat : CompUseEffect
    {
        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            Building_Lifeboat boat = parent as Building_Lifeboat;
            if (boat == null || boat.StoreCount == 0)
                return "CLE_LifeboatBare".Translate().ToString();
            if (boat.Faction != null && boat.Faction != p.Faction)
                return "CLE_LifeboatNotYours".Translate().ToString();
            if (!boat.Open)
                return "CLE_LifeboatOpening".Translate().ToString();
            return true;
        }

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            Building_Lifeboat boat = parent as Building_Lifeboat;
            if (boat != null && usedBy.Map != null)
                boat.Unload(usedBy.Position, usedBy.Map);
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

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // Coming down level under its own engines: no tumble.
            CrashFall.DrawBoat(Lifeboat.Def, drawLoc, Position, boatRot, TimeInAnimation, thingIDNumber);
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
            CellRect rect = CellRect.CenteredOn(cell, Lifeboat.Size.x, Lifeboat.Size.z);
            foreach (IntVec3 c in rect.ExpandedBy(4).ClipInsideMap(map))
            {
                if (c.Fogged(map))
                    map.fogGrid.Unfog(c);
            }
            for (int i = 0; i < 12; i++)
                FleckMaker.ThrowDustPuffThick(rect.RandomCell.ToVector3Shifted(), map, Rand.Range(1.5f, 3f), new Color(0.75f, 0.7f, 0.6f));
            Landed(map, cell);
        }

        /// <summary>Down: the boat itself, and who's in it.</summary>
        protected virtual void Landed(Map map, IntVec3 cell)
        {
            Faction owner = shipFaction == Faction.OfPlayer ? Faction.OfPlayer : null;
            Building_Lifeboat boat = Lifeboat.Land(map, cell, boatRot, owner);
            if (boat == null)
            {
                CrewManifest.Strand(aboard);
                return;
            }
            List<Pawn> people = Lifeboat.Crew(shipFaction, aboard);
            boat.Board(people, shipFaction != Faction.OfPlayer);

            string ship = shipLabel.NullOrEmpty() ? "ship" : shipLabel;
            string text;
            if (people.Count == 0)
                text = "CLE_LifeboatEmpty".Translate(ship);
            else if (aboard > Lifeboat.Seats)
                text = "CLE_LifeboatCrowded".Translate(ship, people.Count, aboard - Lifeboat.Seats);
            else
                text = "CLE_LifeboatCrew".Translate(ship, people.Count);
            text += "\n\n" + "CLE_LifeboatStores".Translate();
            Find.LetterStack.ReceiveLetter("CLE_LifeboatLabel".Translate(), text, LetterDefOf.PositiveEvent, new LookTargets(boat));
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
                        if (p != null && !p.Dead && p.MapHeld != null && p.Faction != Faction.OfPlayer)   // gone is gone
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
            if (GameComponent_Survivors.Independent)
            {
                GameComponent_Survivors.Track(aboard);
                return;
            }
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

        public static void SetOff(Pawn p)
        {
            if (p == null || p.Dead || !p.Spawned || p.Downed || p.Faction == Faction.OfPlayer)
                return;
            if (p.Faction != null)
            {
                // The ship's guards have orders to hold their piece of it: these replace them.
                Lord orders = p.GetLord();
                if (orders != null)
                    orders.Notify_PawnLost(p, PawnLostCondition.LeftVoluntarily);
                LordMaker.MakeNewLord(p.Faction, new LordJob_ExitMapBest(LocomotionUrgency.Walk, false, true), p.Map, new List<Pawn> { p });
                return;
            }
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
